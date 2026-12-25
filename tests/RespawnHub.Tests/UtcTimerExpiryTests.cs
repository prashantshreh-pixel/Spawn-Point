using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RespawnHub.Api.Data;
using RespawnHub.Api.IoT;
using RespawnHub.Shared.Constants;
using RespawnHub.Shared.Enums;
using RespawnHub.Tests.TestDoubles;
using Xunit;

namespace RespawnHub.Tests;

public sealed class UtcTimerExpiryTests
{
    [Fact]
    public async Task ProcessTickAsync_WhenSessionPastScheduledEnd_CompletesSessionReleasesPodPublishesOffAndBroadcastsSignalR()
    {
        var dbName = $"ExpiryTest_{Guid.NewGuid():N}";
        await using var sp = TestDbHelper.CreateServiceProvider(dbName);

        var startUtc = new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);
        var scheduledEndUtc = startUtc.AddHours(1);
        var overdueNowUtc = scheduledEndUtc.AddSeconds(1);

        var (pod, session) = await TestDbHelper.SeedActiveSessionAsync(
            sp,
            startUtc,
            scheduledEndUtc,
            branchId: "main",
            locationId: "floor-1",
            podName: "Pod 1 - PS5 Pro",
            fiveMinuteWarningSent: true,
            podStatus: PodStatus.EndingSoon);

        var mqtt = new FakeMqttPowerPublisher();
        var hub = new FakeLoungeHubContext();
        var worker = TestDbHelper.CreateWorker(sp, mqtt, hub);

        var tickResult = await worker.ProcessTickAsync(overdueNowUtc);

        Assert.Equal(1, tickResult.ActiveSessionsEvaluated);
        Assert.Equal(1, tickResult.SessionsExpired);
        Assert.Equal(0, tickResult.WarningsSent);

        using (var verifyScope = sp.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<RespawnDbContext>();
            var savedSession = await db.GameSessions.SingleAsync(s => s.Id == session.Id);
            var savedPod = await db.Pods.SingleAsync(p => p.Id == pod.Id);

            Assert.Equal(SessionStatus.Completed, savedSession.Status);
            Assert.Equal(overdueNowUtc, savedSession.ActualEndTimeUtc);
            Assert.Equal(PodStatus.Available, savedPod.Status);
        }

        var expectedTopic = $"lounge/main/pod/{pod.Id:D}/tv/power";
        var published = Assert.Single(mqtt.PublishedCommands);
        Assert.Equal(expectedTopic, published.Topic);
        Assert.Equal("OFF", published.Payload);

        var statusBroadcast = Assert.Single(hub.PodStatusChanges);
        Assert.Equal(pod.Id, statusBroadcast.Payload.PodId);
        Assert.Equal("main", statusBroadcast.Payload.BranchId);
        Assert.Equal(PodStatus.Available, statusBroadcast.Payload.Status);
        Assert.Null(statusBroadcast.Payload.ActiveSession);
        Assert.Contains(LoungeHubConstants.BranchGroup("main"), statusBroadcast.TargetGroups);
        Assert.Contains(LoungeHubConstants.AllBranchesGroup, statusBroadcast.TargetGroups);
        Assert.Contains(LoungeHubConstants.PodGroup(pod.Id), statusBroadcast.TargetGroups);
    }

    [Fact]
    public async Task ProcessTickAsync_AtExactZeroRemainingBoundary_ExpiresSessionAndPublishesOff()
    {
        var dbName = $"ExpiryExactBoundary_{Guid.NewGuid():N}";
        await using var sp = TestDbHelper.CreateServiceProvider(dbName);

        var startUtc = new DateTime(2026, 12, 25, 11, 0, 0, DateTimeKind.Utc);
        var scheduledEndUtc = startUtc.AddMinutes(30);

        var (pod, session) = await TestDbHelper.SeedActiveSessionAsync(
            sp,
            startUtc,
            scheduledEndUtc,
            branchId: "west-wing");

        var mqtt = new FakeMqttPowerPublisher();
        var hub = new FakeLoungeHubContext();
        var worker = TestDbHelper.CreateWorker(sp, mqtt, hub);

        var tickResult = await worker.ProcessTickAsync(scheduledEndUtc);

        Assert.Equal(1, tickResult.SessionsExpired);

        using (var verifyScope = sp.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<RespawnDbContext>();
            var savedSession = await db.GameSessions.SingleAsync(s => s.Id == session.Id);
            var savedPod = await db.Pods.SingleAsync(p => p.Id == pod.Id);

            Assert.Equal(SessionStatus.Completed, savedSession.Status);
            Assert.Equal(scheduledEndUtc, savedSession.ActualEndTimeUtc);
            Assert.Equal(PodStatus.Available, savedPod.Status);
        }

        var published = Assert.Single(mqtt.PublishedCommands);
        Assert.Equal($"lounge/west-wing/pod/{pod.Id:D}/tv/power", published.Topic);
        Assert.Equal("OFF", published.Payload);
        Assert.Single(hub.PodStatusChanges);
    }

    [Fact]
    public async Task ProcessTickAsync_WhenPodMqttTopicIsEmptyOrInvalid_FallsBackToCanonicalTvPowerTopic()
    {
        var dbName = $"ExpiryFallbackTopic_{Guid.NewGuid():N}";
        await using var sp = TestDbHelper.CreateServiceProvider(dbName);

        var startUtc = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
        var scheduledEndUtc = startUtc.AddHours(1);

        var (pod, _) = await TestDbHelper.SeedActiveSessionAsync(
            sp,
            startUtc,
            scheduledEndUtc,
            branchId: "NorthBranch",
            explicitMqttTopic: "");

        var mqtt = new FakeMqttPowerPublisher();
        var hub = new FakeLoungeHubContext();
        var worker = TestDbHelper.CreateWorker(sp, mqtt, hub);

        await worker.ProcessTickAsync(scheduledEndUtc.AddSeconds(15));

        var published = Assert.Single(mqtt.PublishedCommands);
        Assert.Equal($"lounge/northbranch/pod/{pod.Id:D}/tv/power", published.Topic);
        Assert.Equal("OFF", published.Payload);
    }

    [Fact]
    public async Task ProcessTickAsync_StatelessRestartResilience_FreshWorkerInstancePicksUpAndExpiresOverdueSessionFromDb()
    {
        // Same shared persistent store name simulates PostgreSQL surviving an API process crash/restart.
        var sharedDbName = $"RestartResilience_{Guid.NewGuid():N}";
        var startUtc = new DateTime(2026, 12, 25, 14, 0, 0, DateTimeKind.Utc);
        var scheduledEndUtc = startUtc.AddHours(1);

        Guid podId;
        Guid sessionId;

        // Process incarnation #1: session is started and monitored while active, then host shuts down.
        await using (var firstHostSp = TestDbHelper.CreateServiceProvider(sharedDbName))
        {
            var (pod, session) = await TestDbHelper.SeedActiveSessionAsync(
                firstHostSp,
                startUtc,
                scheduledEndUtc,
                branchId: "downtown",
                locationId: "level-2",
                podName: "Pod 9 - Xbox Series X");
            podId = pod.Id;
            sessionId = session.Id;

            var firstMqtt = new FakeMqttPowerPublisher();
            var firstHub = new FakeLoungeHubContext();
            var firstWorker = TestDbHelper.CreateWorker(firstHostSp, firstMqtt, firstHub);

            var earlyTick = await firstWorker.ProcessTickAsync(startUtc.AddMinutes(30));
            Assert.Equal(0, earlyTick.SessionsExpired);
            Assert.Empty(firstMqtt.PublishedCommands);
        }

        // Process incarnation #2 (brand-new DI container & worker with zero in-memory timer state):
        // wakes up 12 minutes AFTER scheduled end time and immediately expires the overdue DB session.
        var afterRestartUtc = scheduledEndUtc.AddMinutes(12);
        await using (var restartedHostSp = TestDbHelper.CreateServiceProvider(sharedDbName))
        {
            var restartedMqtt = new FakeMqttPowerPublisher();
            var restartedHub = new FakeLoungeHubContext();
            var restartedWorker = TestDbHelper.CreateWorker(restartedHostSp, restartedMqtt, restartedHub);

            var recoveryTick = await restartedWorker.ProcessTickAsync(afterRestartUtc);

            Assert.Equal(1, recoveryTick.ActiveSessionsEvaluated);
            Assert.Equal(1, recoveryTick.SessionsExpired);

            using var verifyScope = restartedHostSp.CreateScope();
            var db = verifyScope.ServiceProvider.GetRequiredService<RespawnDbContext>();
            var savedSession = await db.GameSessions.SingleAsync(s => s.Id == sessionId);
            var savedPod = await db.Pods.SingleAsync(p => p.Id == podId);

            Assert.Equal(SessionStatus.Completed, savedSession.Status);
            Assert.Equal(afterRestartUtc, savedSession.ActualEndTimeUtc);
            Assert.Equal(PodStatus.Available, savedPod.Status);

            var published = Assert.Single(restartedMqtt.PublishedCommands);
            Assert.Equal($"lounge/downtown/pod/{podId:D}/tv/power", published.Topic);
            Assert.Equal("OFF", published.Payload);

            var broadcast = Assert.Single(restartedHub.PodStatusChanges);
            Assert.Equal(podId, broadcast.Payload.PodId);
            Assert.Equal(PodStatus.Available, broadcast.Payload.Status);
        }
    }

    [Fact]
    public async Task ProcessTickAsync_MultiBranchPods_ExpiresOnlyOverduePodAndSyncsActivePod()
    {
        var dbName = $"MultiBranchExpiry_{Guid.NewGuid():N}";
        await using var sp = TestDbHelper.CreateServiceProvider(dbName);

        var startUtc = new DateTime(2026, 12, 25, 16, 0, 0, DateTimeKind.Utc);
        var (overduePod, overdueSession) = await TestDbHelper.SeedActiveSessionAsync(
            sp,
            startUtc,
            startUtc.AddMinutes(30),
            branchId: "branch-a",
            locationId: "zone-1",
            podName: "A1");

        var (activePod, activeSession) = await TestDbHelper.SeedActiveSessionAsync(
            sp,
            startUtc,
            startUtc.AddMinutes(90),
            branchId: "branch-b",
            locationId: "zone-2",
            podName: "B1");

        var mqtt = new FakeMqttPowerPublisher();
        var hub = new FakeLoungeHubContext();
        var worker = TestDbHelper.CreateWorker(sp, mqtt, hub);

        var tickNow = startUtc.AddMinutes(35);
        var result = await worker.ProcessTickAsync(tickNow);

        Assert.Equal(2, result.ActiveSessionsEvaluated);
        Assert.Equal(1, result.SessionsExpired);
        Assert.Equal(1, result.CountdownSyncsSent);

        var published = Assert.Single(mqtt.PublishedCommands);
        Assert.Equal($"lounge/branch-a/pod/{overduePod.Id:D}/tv/power", published.Topic);
        Assert.Equal("OFF", published.Payload);

        var sync = Assert.Single(hub.CountdownSyncs);
        Assert.Equal(activePod.Id, sync.Payload.PodId);
        Assert.Equal(activeSession.Id, sync.Payload.GameSessionId);
        Assert.Equal("branch-b", sync.Payload.BranchId);

        using var verifyScope = sp.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<RespawnDbContext>();
        Assert.Equal(SessionStatus.Completed, (await db.GameSessions.SingleAsync(s => s.Id == overdueSession.Id)).Status);
        Assert.Equal(SessionStatus.Active, (await db.GameSessions.SingleAsync(s => s.Id == activeSession.Id)).Status);
    }

    [Fact]
    public async Task ProcessTickAsync_WhenMqttPublisherThrows_StillCompletesSessionAndBroadcastsSignalR()
    {
        var dbName = $"MqttFailureResilience_{Guid.NewGuid():N}";
        await using var sp = TestDbHelper.CreateServiceProvider(dbName);

        var startUtc = new DateTime(2026, 12, 25, 18, 0, 0, DateTimeKind.Utc);
        var scheduledEndUtc = startUtc.AddMinutes(30);

        var (pod, session) = await TestDbHelper.SeedActiveSessionAsync(sp, startUtc, scheduledEndUtc);

        var mqtt = new FakeMqttPowerPublisher
        {
            ExceptionToThrow = new InvalidOperationException("Simulated broker outage")
        };
        var hub = new FakeLoungeHubContext();
        var worker = TestDbHelper.CreateWorker(sp, mqtt, hub);

        var result = await worker.ProcessTickAsync(scheduledEndUtc.AddSeconds(5));

        Assert.Equal(1, result.SessionsExpired);
        Assert.Single(hub.PodStatusChanges);

        using var verifyScope = sp.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<RespawnDbContext>();
        Assert.Equal(SessionStatus.Completed, (await db.GameSessions.SingleAsync(s => s.Id == session.Id)).Status);
        Assert.Equal(PodStatus.Available, (await db.Pods.SingleAsync(p => p.Id == pod.Id)).Status);
    }

    [Theory]
    [InlineData(SessionStatus.Completed)]
    [InlineData(SessionStatus.Cancelled)]
    public void EvaluateSession_NonActiveStatus_ReturnsNoneEvenWhenPastEndTime(SessionStatus status)
    {
        var endUtc = new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);
        var action = SessionTimerLogic.EvaluateSession(status, endUtc, false, endUtc.AddMinutes(10));

        Assert.Equal(SessionTimerAction.None, action);
    }
}
