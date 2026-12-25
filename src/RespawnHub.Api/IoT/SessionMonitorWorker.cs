using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RespawnHub.Api.Hubs;
using RespawnHub.Shared.Dtos;
using RespawnHub.Shared.Enums;

namespace RespawnHub.Api.IoT;

public sealed record SessionMonitorTickResult(
    int ActiveSessionsEvaluated,
    int WarningsSent,
    int SessionsExpired,
    int CountdownSyncsSent);

/// <summary>
/// Stateless UTC background timer engine that polls active sessions from persistent storage,
/// triggers 5-minute warnings, completes expired sessions, publishes safe TV smart-plug MQTT "OFF"
/// commands (HDMI-CEC Rest Mode), and broadcasts periodic SignalR countdown syncs.
/// </summary>
public sealed class SessionMonitorWorker : BackgroundService
{
    private readonly ISessionStateStore _sessionStateStore;
    private readonly IMqttPowerPublisher _mqttPowerPublisher;
    private readonly IHubContext<LoungeHub, ILoungeHubClient> _hubContext;
    private readonly MqttOptions _options;
    private readonly ILogger<SessionMonitorWorker> _logger;
    private DateTime? _lastCountdownSyncUtc;

    public SessionMonitorWorker(
        IServiceScopeFactory scopeFactory,
        IMqttPowerPublisher mqttPowerPublisher,
        IHubContext<LoungeHub, ILoungeHubClient> hubContext,
        IOptions<MqttOptions> options,
        ILogger<SessionMonitorWorker> logger,
        ISessionStateStore? sessionStateStore = null)
    {
        ArgumentNullException.ThrowIfNull(scopeFactory);
        ArgumentNullException.ThrowIfNull(mqttPowerPublisher);
        ArgumentNullException.ThrowIfNull(hubContext);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _sessionStateStore = sessionStateStore ?? new EfCoreSessionStateStore(scopeFactory);
        _mqttPowerPublisher = mqttPowerPublisher;
        _hubContext = hubContext;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var pollInterval = TimeSpan.FromSeconds(Math.Max(1, _options.PollIntervalSeconds));
        _logger.LogInformation(
            "SessionMonitorWorker started (PollInterval={PollSeconds}s, CountdownSyncInterval={SyncSeconds}s, MqttEnabled={MqttEnabled}).",
            pollInterval.TotalSeconds,
            _options.CountdownSyncIntervalSeconds,
            _options.Enabled);

        // Run an immediate startup sweep so overdue sessions after a host restart expire right away.
        await SafeProcessTickAsync(stoppingToken);

        using var timer = new PeriodicTimer(pollInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await SafeProcessTickAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogInformation("SessionMonitorWorker stopping gracefully.");
        }
    }

    /// <summary>
    /// Executes a single deterministic UTC evaluation tick against persistent active session state.
    /// Exposed publicly so unit tests can directly verify 5-minute warnings, expiry, MQTT commands,
    /// SignalR broadcasts, and restart resilience without real-time delays.
    /// </summary>
    public async Task<SessionMonitorTickResult> ProcessTickAsync(
        DateTime utcNow,
        CancellationToken ct = default)
    {
        var normalizedNow = SessionTimerLogic.NormalizeUtc(utcNow);
        var activeSessions = await _sessionStateStore.GetActiveSessionsAsync(ct);

        if (activeSessions.Count == 0)
        {
            return new SessionMonitorTickResult(0, 0, 0, 0);
        }

        var syncIntervalSeconds = Math.Max(0, _options.CountdownSyncIntervalSeconds);
        var shouldSyncCountdown =
            syncIntervalSeconds == 0 ||
            !_lastCountdownSyncUtc.HasValue ||
            (normalizedNow - _lastCountdownSyncUtc.Value) >= TimeSpan.FromSeconds(syncIntervalSeconds) ||
            normalizedNow < _lastCountdownSyncUtc.Value;

        var warningsSent = 0;
        var sessionsExpired = 0;
        var countdownSyncsSent = 0;

        foreach (var snapshot in activeSessions)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                var action = SessionTimerLogic.EvaluateSession(
                    SessionStatus.Active,
                    snapshot.ScheduledEndTimeUtc,
                    snapshot.FiveMinuteWarningSent,
                    normalizedNow);

                if (action == SessionTimerAction.Expire)
                {
                    var expired = await _sessionStateStore.TryCompleteExpiredSessionAsync(
                        snapshot.GameSessionId,
                        normalizedNow,
                        ct);

                    if (expired is not null)
                    {
                        sessionsExpired++;

                        await SafeTurnOffTvAsync(expired.MqttTopic, snapshot.PodId, snapshot.GameSessionId, ct);
                        await SafeBroadcastAsync(
                            () => _hubContext.BroadcastPodStatusChangedAsync(expired.PodStatusChanged),
                            "PodStatusChanged",
                            snapshot.PodId);
                    }

                    continue;
                }

                var currentPodStatus = snapshot.PodStatus;
                var currentWarningSent = snapshot.FiveMinuteWarningSent;

                if (action == SessionTimerAction.FiveMinuteWarning)
                {
                    var warning = await _sessionStateStore.TryMarkFiveMinuteWarningSentAsync(
                        snapshot.GameSessionId,
                        normalizedNow,
                        ct);

                    if (warning is not null)
                    {
                        warningsSent++;
                        currentPodStatus = PodStatus.EndingSoon;
                        currentWarningSent = true;

                        await SafeBroadcastAsync(
                            () => _hubContext.BroadcastFiveMinuteWarningAsync(warning.Warning),
                            "FiveMinuteWarning",
                            snapshot.PodId);
                    }
                }

                if (shouldSyncCountdown)
                {
                    var syncDto = new CountdownSyncDto
                    {
                        PodId = snapshot.PodId,
                        GameSessionId = snapshot.GameSessionId,
                        BranchId = snapshot.BranchId,
                        PodStatus = currentPodStatus,
                        StartTimeUtc = snapshot.StartTimeUtc,
                        ScheduledEndTimeUtc = snapshot.ScheduledEndTimeUtc,
                        RemainingSeconds = SessionTimerLogic.GetRemainingSeconds(snapshot.ScheduledEndTimeUtc, normalizedNow),
                        FiveMinuteWarningSent = currentWarningSent,
                        ServerUtcNow = normalizedNow
                    };

                    await SafeBroadcastAsync(
                        () => _hubContext.BroadcastCountdownSyncAsync(syncDto),
                        "CountdownSync",
                        snapshot.PodId);
                    countdownSyncsSent++;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error evaluating active session {SessionId} on pod {PodId}. Continuing with remaining pods.",
                    snapshot.GameSessionId,
                    snapshot.PodId);
            }
        }

        if (shouldSyncCountdown)
        {
            _lastCountdownSyncUtc = normalizedNow;
        }

        return new SessionMonitorTickResult(
            activeSessions.Count,
            warningsSent,
            sessionsExpired,
            countdownSyncsSent);
    }

    private async Task SafeProcessTickAsync(CancellationToken stoppingToken)
    {
        try
        {
            await ProcessTickAsync(DateTime.UtcNow, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Expected during host shutdown.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception during SessionMonitorWorker tick; worker will retry on next poll.");
        }
    }

    private async Task SafeTurnOffTvAsync(string mqttTopic, Guid podId, Guid sessionId, CancellationToken ct)
    {
        try
        {
            var published = await _mqttPowerPublisher.TurnOffTvAsync(mqttTopic, ct);
            if (!published)
            {
                _logger.LogWarning(
                    "Session {SessionId} on pod {PodId} expired, but MQTT 'OFF' could not be delivered to '{Topic}'.",
                    sessionId,
                    podId,
                    mqttTopic);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Unexpected error publishing MQTT 'OFF' to '{Topic}' for expired session {SessionId} on pod {PodId}.",
                mqttTopic,
                sessionId,
                podId);
        }
    }

    private async Task SafeBroadcastAsync(Func<Task> broadcastAction, string eventName, Guid podId)
    {
        try
        {
            await broadcastAction();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Failed to broadcast SignalR {EventName} for pod {PodId}.",
                eventName,
                podId);
        }
    }
}
