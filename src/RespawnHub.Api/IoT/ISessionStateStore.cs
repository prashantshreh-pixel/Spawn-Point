using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RespawnHub.Api.Data;
using RespawnHub.Shared.Dtos;
using RespawnHub.Shared.Enums;

namespace RespawnHub.Api.IoT;

public sealed record ActiveSessionSnapshot(
    Guid GameSessionId,
    Guid PodId,
    string BranchId,
    string LocationId,
    string PodName,
    string QrSlug,
    string MqttTopic,
    PodStatus PodStatus,
    DateTime StartTimeUtc,
    DateTime ScheduledEndTimeUtc,
    decimal TotalAmount,
    bool FiveMinuteWarningSent);

public sealed record SessionWarningResult(FiveMinuteWarningDto Warning);

public sealed record SessionExpirationResult(PodStatusChangedDto PodStatusChanged, string MqttTopic);

/// <summary>
/// Lightweight persistence abstraction for active session timer state.
/// Defaults to EF Core / PostgreSQL so host restarts never lose timers, while enabling
/// Redis-backed horizontal scale-out for 50+ pods across multiple branches.
/// </summary>
public interface ISessionStateStore
{
    Task<IReadOnlyList<ActiveSessionSnapshot>> GetActiveSessionsAsync(CancellationToken cancellationToken = default);

    Task<SessionWarningResult?> TryMarkFiveMinuteWarningSentAsync(
        Guid sessionId,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task<SessionExpirationResult?> TryCompleteExpiredSessionAsync(
        Guid sessionId,
        DateTime utcNow,
        CancellationToken cancellationToken = default);
}

public sealed class EfCoreSessionStateStore : ISessionStateStore
{
    private readonly IServiceScopeFactory _scopeFactory;

    public EfCoreSessionStateStore(IServiceScopeFactory scopeFactory)
    {
        ArgumentNullException.ThrowIfNull(scopeFactory);
        _scopeFactory = scopeFactory;
    }

    public async Task<IReadOnlyList<ActiveSessionSnapshot>> GetActiveSessionsAsync(
        CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RespawnDbContext>();

        var sessions = await db.GameSessions
            .AsNoTracking()
            .Include(s => s.Pod)
            .Where(s => s.Status == SessionStatus.Active)
            .ToListAsync(cancellationToken);

        return sessions
            .Select(s =>
            {
                var branchId = !string.IsNullOrWhiteSpace(s.Pod?.BranchId) ? s.Pod.BranchId : s.BranchId;
                var locationId = !string.IsNullOrWhiteSpace(s.Pod?.LocationId) ? s.Pod.LocationId : s.LocationId;

                return new ActiveSessionSnapshot(
                    GameSessionId: s.Id,
                    PodId: s.PodId,
                    BranchId: branchId,
                    LocationId: locationId,
                    PodName: s.Pod?.Name ?? string.Empty,
                    QrSlug: s.Pod?.QrSlug ?? string.Empty,
                    MqttTopic: s.Pod?.MqttTopic ?? string.Empty,
                    PodStatus: s.Pod?.Status ?? PodStatus.Active,
                    StartTimeUtc: SessionTimerLogic.NormalizeUtc(s.StartTimeUtc),
                    ScheduledEndTimeUtc: SessionTimerLogic.NormalizeUtc(s.ScheduledEndTimeUtc),
                    TotalAmount: s.TotalAmount,
                    FiveMinuteWarningSent: s.FiveMinuteWarningSent);
            })
            .ToList();
    }

    public async Task<SessionWarningResult?> TryMarkFiveMinuteWarningSentAsync(
        Guid sessionId,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var normalizedNow = SessionTimerLogic.NormalizeUtc(utcNow);

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RespawnDbContext>();

        var session = await db.GameSessions
            .Include(s => s.Pod)
            .FirstOrDefaultAsync(s => s.Id == sessionId, cancellationToken);

        if (session is null ||
            SessionTimerLogic.EvaluateSession(session, normalizedNow) != SessionTimerAction.FiveMinuteWarning)
        {
            return null;
        }

        session.FiveMinuteWarningSent = true;
        if (session.Pod is not null)
        {
            session.Pod.Status = PodStatus.EndingSoon;
        }

        await db.SaveChangesAsync(cancellationToken);

        var branchId = !string.IsNullOrWhiteSpace(session.Pod?.BranchId) ? session.Pod.BranchId : session.BranchId;
        var podName = session.Pod?.Name ?? string.Empty;
        var qrSlug = session.Pod?.QrSlug ?? string.Empty;
        var scheduledEndUtc = SessionTimerLogic.NormalizeUtc(session.ScheduledEndTimeUtc);
        var remainingSeconds = SessionTimerLogic.GetRemainingSeconds(scheduledEndUtc, normalizedNow);
        var label = string.IsNullOrWhiteSpace(podName) ? "Your pod" : podName;

        var dto = new FiveMinuteWarningDto
        {
            PodId = session.PodId,
            GameSessionId = session.Id,
            BranchId = branchId,
            PodName = podName,
            QrSlug = qrSlug,
            ScheduledEndTimeUtc = scheduledEndUtc,
            RemainingSeconds = remainingSeconds,
            Message = $"{label} has {FormatRemainingText(remainingSeconds)} remaining. Save your game or extend your session before TV auto-shutdown.",
            ServerUtcNow = normalizedNow
        };

        return new SessionWarningResult(dto);
    }

    public async Task<SessionExpirationResult?> TryCompleteExpiredSessionAsync(
        Guid sessionId,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var normalizedNow = SessionTimerLogic.NormalizeUtc(utcNow);

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RespawnDbContext>();

        var session = await db.GameSessions
            .Include(s => s.Pod)
            .FirstOrDefaultAsync(s => s.Id == sessionId, cancellationToken);

        if (session is null ||
            SessionTimerLogic.EvaluateSession(session, normalizedNow) != SessionTimerAction.Expire)
        {
            return null;
        }

        session.Status = SessionStatus.Completed;
        session.ActualEndTimeUtc = normalizedNow;

        if (session.Pod is not null)
        {
            session.Pod.Status = PodStatus.Available;
        }

        await db.SaveChangesAsync(cancellationToken);

        var branchId = !string.IsNullOrWhiteSpace(session.Pod?.BranchId) ? session.Pod.BranchId : session.BranchId;
        var locationId = !string.IsNullOrWhiteSpace(session.Pod?.LocationId) ? session.Pod.LocationId : session.LocationId;
        var podName = session.Pod?.Name ?? string.Empty;
        var qrSlug = session.Pod?.QrSlug ?? string.Empty;
        var mqttTopic = MqttTopicFormatter.ResolveTvPowerTopic(session.Pod?.MqttTopic, branchId, session.PodId);

        var dto = new PodStatusChangedDto
        {
            PodId = session.PodId,
            BranchId = branchId,
            LocationId = locationId,
            PodName = podName,
            QrSlug = qrSlug,
            Status = PodStatus.Available,
            ActiveSession = null,
            CurrentTabTotal = 0m,
            ServerUtcNow = normalizedNow
        };

        return new SessionExpirationResult(dto, mqttTopic);
    }

    private static string FormatRemainingText(int remainingSeconds)
    {
        var minutes = remainingSeconds / 60;
        var seconds = remainingSeconds % 60;
        return minutes > 0
            ? $"{minutes:D2}:{seconds:D2}"
            : $"{seconds}s";
    }
}
