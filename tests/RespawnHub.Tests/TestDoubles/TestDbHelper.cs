using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RespawnHub.Api.Data;
using RespawnHub.Api.Data.Entities;
using RespawnHub.Api.IoT;
using RespawnHub.Shared.Enums;

namespace RespawnHub.Tests.TestDoubles;

public static class TestDbHelper
{
    public static ServiceProvider CreateServiceProvider(string databaseName)
    {
        var services = new ServiceCollection();
        services.AddDbContext<RespawnDbContext>(options => options.UseInMemoryDatabase(databaseName));
        return services.BuildServiceProvider();
    }

    public static SessionMonitorWorker CreateWorker(
        IServiceProvider serviceProvider,
        FakeMqttPowerPublisher mqttPublisher,
        FakeLoungeHubContext hubContext,
        MqttOptions? options = null)
    {
        var scopeFactory = serviceProvider.GetRequiredService<IServiceScopeFactory>();
        return new SessionMonitorWorker(
            scopeFactory,
            mqttPublisher,
            hubContext,
            Options.Create(options ?? new MqttOptions
            {
                Enabled = true,
                PollIntervalSeconds = 1,
                CountdownSyncIntervalSeconds = 5
            }),
            NullLogger<SessionMonitorWorker>.Instance);
    }

    public static async Task<(Pod Pod, GameSession Session)> SeedActiveSessionAsync(
        IServiceProvider serviceProvider,
        DateTime startUtc,
        DateTime scheduledEndUtc,
        string branchId = "main",
        string locationId = "floor-1",
        string podName = "Pod 1 - PS5",
        decimal hourlyRate = 12.00m,
        string? explicitMqttTopic = null,
        bool fiveMinuteWarningSent = false,
        PodStatus podStatus = PodStatus.Active)
    {
        using var scope = serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RespawnDbContext>();

        var podId = Guid.NewGuid();
        var pod = new Pod
        {
            Id = podId,
            BranchId = branchId,
            LocationId = locationId,
            Name = podName,
            ConsoleType = ConsoleType.PS5,
            HourlyRate = hourlyRate,
            QrSlug = $"pod-{podId.ToString("N")[..8]}",
            MqttTopic = explicitMqttTopic ?? MqttTopicFormatter.FormatTvPowerTopic(branchId, podId),
            Status = podStatus
        };

        var session = new GameSession
        {
            Id = Guid.NewGuid(),
            BranchId = branchId,
            LocationId = locationId,
            PodId = podId,
            StartTimeUtc = startUtc,
            ScheduledEndTimeUtc = scheduledEndUtc,
            Status = SessionStatus.Active,
            TotalAmount = hourlyRate,
            FiveMinuteWarningSent = fiveMinuteWarningSent
        };

        db.Pods.Add(pod);
        db.GameSessions.Add(session);
        await db.SaveChangesAsync();

        return (pod, session);
    }
}
