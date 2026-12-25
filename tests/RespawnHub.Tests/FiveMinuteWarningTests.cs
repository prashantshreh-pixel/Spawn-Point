using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RespawnHub.Api.Data;
using RespawnHub.Api.IoT;
using RespawnHub.Shared.Constants;
using RespawnHub.Shared.Enums;
using RespawnHub.Tests.TestDoubles;
using Xunit;

namespace RespawnHub.Tests;

public sealed class FiveMinuteWarningTests
{
    [Fact]
    public async Task ProcessTickAsync_At0501Remaining_DoesNotEmitWarningOrChangePodStatus()
    {
        var dbName = $"Warning0501_{Guid.NewGuid():N}";
        await using var sp = TestDbHelper.CreateServiceProvider(dbName);

        var startUtc = new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);
        var scheduledEndUtc = startUtc.AddHours(1);
        var tickAt0501 = scheduledEndUtc.AddMinutes(-5).AddSeconds(-1);

        var (pod, session) = await TestDbHelper.SeedActiveSessionAsync(sp, startUtc, scheduledEndUtc);

        var mqtt = new FakeMqttPowerPublisher();
        var hub = new FakeLoungeHubContext();
        var worker = TestDbHelper.CreateWorker(sp, mqtt, hub);

        Assert.Equal(
            SessionTimerAction.None,
            SessionTimerLogic.EvaluateSession(SessionStatus.Active, scheduledEndUtc, false, tickAt0501));

        var result = await worker.ProcessTickAsync(tickAt0501);

        Assert.Equal(0, result.WarningsSent);
        Assert.Equal(0, result.SessionsExpired);
        Assert.Empty(hub.FiveMinuteWarnings);
        Assert.Empty(mqtt.PublishedCommands);

        using var verifyScope = sp.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<RespawnDbContext>();
        var savedSession = await db.GameSessions.SingleAsync(s => s.Id == session.Id);
        var savedPod = await db.Pods.SingleAsync(p => p.Id == pod.Id);

        Assert.False(savedSession.FiveMinuteWarningSent);
        Assert.Equal(PodStatus.Active, savedPod.Status);
    }

    [Theory]
    [InlineData(300)] // Exact 05:00 remaining
    [InlineData(270)] // 04:30 remaining
    public async Task ProcessTickAsync_At0500Or0430Remaining_EmitsFiveMinuteWarningAndUpdatesState(int remainingSeconds)
    {
        var dbName = $"WarningEmit_{remainingSeconds}_{Guid.NewGuid():N}";
        await using var sp = TestDbHelper.CreateServiceProvider(dbName);

        var startUtc = new DateTime(2026, 12, 25, 11, 0, 0, DateTimeKind.Utc);
        var scheduledEndUtc = startUtc.AddHours(1);
        var tickUtc = scheduledEndUtc.AddSeconds(-remainingSeconds);

        var (pod, session) = await TestDbHelper.SeedActiveSessionAsync(
            sp,
            startUtc,
            scheduledEndUtc,
            branchId: "main",
            podName: "Pod 2 - PS5");

        var mqtt = new FakeMqttPowerPublisher();
        var hub = new FakeLoungeHubContext();
        var worker = TestDbHelper.CreateWorker(sp, mqtt, hub);

        var result = await worker.ProcessTickAsync(tickUtc);

        Assert.Equal(1, result.WarningsSent);
        Assert.Equal(0, result.SessionsExpired);
        Assert.Empty(mqtt.PublishedCommands);

        using (var verifyScope = sp.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<RespawnDbContext>();
            var savedSession = await db.GameSessions.SingleAsync(s => s.Id == session.Id);
            var savedPod = await db.Pods.SingleAsync(p => p.Id == pod.Id);

            Assert.True(savedSession.FiveMinuteWarningSent);
            Assert.Equal(PodStatus.EndingSoon, savedPod.Status);
        }

        var warning = Assert.Single(hub.FiveMinuteWarnings);
        Assert.Equal(pod.Id, warning.Payload.PodId);
        Assert.Equal(session.Id, warning.Payload.GameSessionId);
        Assert.Equal("main", warning.Payload.BranchId);
        Assert.Equal(remainingSeconds, warning.Payload.RemainingSeconds);
        Assert.Equal(scheduledEndUtc, warning.Payload.ScheduledEndTimeUtc);
        Assert.Contains(LoungeHubConstants.BranchGroup("main"), warning.TargetGroups);
        Assert.Contains(LoungeHubConstants.AllBranchesGroup, warning.TargetGroups);
        Assert.Contains(LoungeHubConstants.PodGroup(pod.Id), warning.TargetGroups);
    }

    [Fact]
    public async Task ProcessTickAsync_SubsequentTicksAfterWarning_DoesNotDuplicateWarning()
    {
        var dbName = $"WarningNoDuplicate_{Guid.NewGuid():N}";
        await using var sp = TestDbHelper.CreateServiceProvider(dbName);

        var startUtc = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
        var scheduledEndUtc = startUtc.AddHours(1);

        var (pod, session) = await TestDbHelper.SeedActiveSessionAsync(sp, startUtc, scheduledEndUtc);

        var mqtt = new FakeMqttPowerPublisher();
        var hub = new FakeLoungeHubContext();
        var worker = TestDbHelper.CreateWorker(sp, mqtt, hub);

        // First warning at 04:30 remaining
        var firstTick = await worker.ProcessTickAsync(scheduledEndUtc.AddMinutes(-4).AddSeconds(-30));
        // Subsequent ticks at 03:00 and 00:30 remaining
        var secondTick = await worker.ProcessTickAsync(scheduledEndUtc.AddMinutes(-3));
        var thirdTick = await worker.ProcessTickAsync(scheduledEndUtc.AddSeconds(-30));

        Assert.Equal(1, firstTick.WarningsSent);
        Assert.Equal(0, secondTick.WarningsSent);
        Assert.Equal(0, thirdTick.WarningsSent);
        Assert.Single(hub.FiveMinuteWarnings);

        using var verifyScope = sp.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<RespawnDbContext>();
        var savedSession = await db.GameSessions.SingleAsync(s => s.Id == session.Id);
        var savedPod = await db.Pods.SingleAsync(p => p.Id == pod.Id);

        Assert.True(savedSession.FiveMinuteWarningSent);
        Assert.Equal(PodStatus.EndingSoon, savedPod.Status);
    }

    [Fact]
    public async Task ProcessTickAsync_WhenExtendedBackOverFiveMinutes_RearmsWarningAndEmitsAgainLater()
    {
        var dbName = $"WarningRearm_{Guid.NewGuid():N}";
        await using var sp = TestDbHelper.CreateServiceProvider(dbName);

        var startUtc = new DateTime(2026, 12, 25, 13, 0, 0, DateTimeKind.Utc);
        var initialEndUtc = startUtc.AddHours(1);

        var (pod, session) = await TestDbHelper.SeedActiveSessionAsync(
            sp,
            startUtc,
            initialEndUtc,
            hourlyRate: 12.00m);

        var mqtt = new FakeMqttPowerPublisher();
        var hub = new FakeLoungeHubContext();
        var worker = TestDbHelper.CreateWorker(sp, mqtt, hub);

        // 1. Trigger initial 5-minute warning at 04:00 remaining
        var warnTime1 = initialEndUtc.AddMinutes(-4);
        var firstWarnTick = await worker.ProcessTickAsync(warnTime1);
        Assert.Equal(1, firstWarnTick.WarningsSent);
        Assert.Single(hub.FiveMinuteWarnings);

        // 2. Extend session by +30m (now 34:00 remaining > 05:00 -> re-arms warning & restores PodStatus.Active)
        var extendTime = initialEndUtc.AddMinutes(-3);
        DateTime newEndUtc;
        using (var extendScope = sp.CreateScope())
        {
            var db = extendScope.ServiceProvider.GetRequiredService<RespawnDbContext>();
            var trackedSession = await db.GameSessions
                .Include(s => s.Pod)
                .SingleAsync(s => s.Id == session.Id);

            var calc = SessionTimerLogic.ApplyExtension(trackedSession, extendTime, additionalMinutes: 30, hourlyRate: 12.00m);
            await db.SaveChangesAsync();

            Assert.True(calc.ShouldResetFiveMinuteWarning);
            Assert.False(trackedSession.FiveMinuteWarningSent);
            Assert.Equal(PodStatus.Active, trackedSession.Pod!.Status);
            newEndUtc = trackedSession.ScheduledEndTimeUtc;
        }

        // 3. Tick at 10:00 remaining -> no warning
        var midTick = await worker.ProcessTickAsync(newEndUtc.AddMinutes(-10));
        Assert.Equal(0, midTick.WarningsSent);
        Assert.Single(hub.FiveMinuteWarnings);

        // 4. Tick at 04:45 remaining before the NEW scheduled end -> warning fires a second time!
        var warnTime2 = newEndUtc.AddMinutes(-4).AddSeconds(-45);
        var secondWarnTick = await worker.ProcessTickAsync(warnTime2);
        Assert.Equal(1, secondWarnTick.WarningsSent);
        Assert.Equal(2, hub.FiveMinuteWarnings.Count);
        Assert.Equal(newEndUtc, hub.FiveMinuteWarnings[1].Payload.ScheduledEndTimeUtc);
        Assert.Equal(285, hub.FiveMinuteWarnings[1].Payload.RemainingSeconds);

        using var verifyScope = sp.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<RespawnDbContext>();
        var finalSession = await verifyDb.GameSessions.SingleAsync(s => s.Id == session.Id);
        var finalPod = await verifyDb.Pods.SingleAsync(p => p.Id == pod.Id);
        Assert.True(finalSession.FiveMinuteWarningSent);
        Assert.Equal(PodStatus.EndingSoon, finalPod.Status);
    }

    [Fact]
    public async Task ProcessTickAsync_WhenSmallExtensionStillLeavesUnderFiveMinutes_DoesNotRearmDuplicateWarning()
    {
        var dbName = $"WarningNoRearmSmallExt_{Guid.NewGuid():N}";
        await using var sp = TestDbHelper.CreateServiceProvider(dbName);

        var startUtc = new DateTime(2026, 12, 25, 14, 0, 0, DateTimeKind.Utc);
        var initialEndUtc = startUtc.AddHours(1);

        var (_, session) = await TestDbHelper.SeedActiveSessionAsync(sp, startUtc, initialEndUtc);

        var mqtt = new FakeMqttPowerPublisher();
        var hub = new FakeLoungeHubContext();
        var worker = TestDbHelper.CreateWorker(sp, mqtt, hub);

        // Emit warning at 01:00 remaining
        var warnTime = initialEndUtc.AddMinutes(-1);
        await worker.ProcessTickAsync(warnTime);
        Assert.Single(hub.FiveMinuteWarnings);

        // Extend by +2 minutes -> total remaining is 03:00 (still <= 05:00)
        using (var extendScope = sp.CreateScope())
        {
            var db = extendScope.ServiceProvider.GetRequiredService<RespawnDbContext>();
            var tracked = await db.GameSessions.Include(s => s.Pod).SingleAsync(s => s.Id == session.Id);
            var calc = SessionTimerLogic.ApplyExtension(tracked, warnTime, additionalMinutes: 2, hourlyRate: 12.00m);
            await db.SaveChangesAsync();

            Assert.False(calc.ShouldResetFiveMinuteWarning);
            Assert.True(tracked.FiveMinuteWarningSent);
            Assert.Equal(PodStatus.EndingSoon, tracked.Pod!.Status);
        }

        // Next tick at 02:30 remaining should NOT emit a duplicate warning
        var tick = await worker.ProcessTickAsync(warnTime.AddSeconds(30));
        Assert.Equal(0, tick.WarningsSent);
        Assert.Single(hub.FiveMinuteWarnings);
    }
}
