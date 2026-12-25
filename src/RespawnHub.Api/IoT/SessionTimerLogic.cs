using RespawnHub.Api.Data.Entities;
using RespawnHub.Shared.Enums;

namespace RespawnHub.Api.IoT;

public enum SessionTimerAction
{
    None = 0,
    FiveMinuteWarning = 1,
    Expire = 2
}

public sealed record SessionExtensionCalculation(
    DateTime EffectiveBaseTimeUtc,
    DateTime NewScheduledEndTimeUtc,
    int AdditionalMinutes,
    decimal AdditionalCharge,
    decimal NewTotalAmount,
    bool ShouldResetFiveMinuteWarning);

/// <summary>
/// Pure, stateless UTC timer and extension calculation logic.
/// Always derives state from <c>ScheduledEndTimeUtc - utcNow</c> so server restarts never lose timers.
/// </summary>
public static class SessionTimerLogic
{
    public static readonly TimeSpan FiveMinuteWarningThreshold = TimeSpan.FromMinutes(5);

    public static DateTime NormalizeUtc(DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

    public static SessionTimerAction EvaluateSession(GameSession session, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(session);

        return EvaluateSession(
            session.Status,
            session.ScheduledEndTimeUtc,
            session.FiveMinuteWarningSent,
            utcNow);
    }

    public static SessionTimerAction EvaluateSession(
        SessionStatus status,
        DateTime scheduledEndTimeUtc,
        bool fiveMinuteWarningSent,
        DateTime utcNow)
    {
        if (status != SessionStatus.Active)
        {
            return SessionTimerAction.None;
        }

        var remaining = NormalizeUtc(scheduledEndTimeUtc) - NormalizeUtc(utcNow);

        if (remaining <= TimeSpan.Zero)
        {
            return SessionTimerAction.Expire;
        }

        if (remaining <= FiveMinuteWarningThreshold && !fiveMinuteWarningSent)
        {
            return SessionTimerAction.FiveMinuteWarning;
        }

        return SessionTimerAction.None;
    }

    public static TimeSpan GetRemainingTime(DateTime scheduledEndTimeUtc, DateTime utcNow)
    {
        var remaining = NormalizeUtc(scheduledEndTimeUtc) - NormalizeUtc(utcNow);
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    public static int GetRemainingSeconds(DateTime scheduledEndTimeUtc, DateTime utcNow)
    {
        var remaining = NormalizeUtc(scheduledEndTimeUtc) - NormalizeUtc(utcNow);
        if (remaining <= TimeSpan.Zero)
        {
            return 0;
        }

        return (int)Math.Ceiling(remaining.TotalSeconds);
    }

    public static decimal CalculateProratedCharge(int durationMinutes, decimal hourlyRate)
    {
        if (durationMinutes <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(durationMinutes),
                durationMinutes,
                "Duration in minutes must be greater than zero.");
        }

        if (hourlyRate < 0m)
        {
            throw new ArgumentOutOfRangeException(
                nameof(hourlyRate),
                hourlyRate,
                "Hourly rate cannot be negative.");
        }

        return Math.Round(hourlyRate * (durationMinutes / 60m), 2, MidpointRounding.AwayFromZero);
    }

    public static SessionExtensionCalculation CalculateExtension(
        DateTime currentScheduledEndUtc,
        DateTime utcNow,
        int additionalMinutes,
        decimal hourlyRate,
        decimal currentTotalAmount)
    {
        if (additionalMinutes <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(additionalMinutes),
                additionalMinutes,
                "Additional minutes must be greater than zero.");
        }

        if (hourlyRate < 0m)
        {
            throw new ArgumentOutOfRangeException(
                nameof(hourlyRate),
                hourlyRate,
                "Hourly rate cannot be negative.");
        }

        if (currentTotalAmount < 0m)
        {
            throw new ArgumentOutOfRangeException(
                nameof(currentTotalAmount),
                currentTotalAmount,
                "Current total amount cannot be negative.");
        }

        var normalizedEnd = NormalizeUtc(currentScheduledEndUtc);
        var normalizedNow = NormalizeUtc(utcNow);
        var effectiveBase = normalizedEnd > normalizedNow ? normalizedEnd : normalizedNow;
        var newScheduledEnd = effectiveBase.AddMinutes(additionalMinutes);

        var additionalCharge = CalculateProratedCharge(additionalMinutes, hourlyRate);
        var newTotalAmount = Math.Round(currentTotalAmount + additionalCharge, 2, MidpointRounding.AwayFromZero);
        var shouldResetWarning = (newScheduledEnd - normalizedNow) > FiveMinuteWarningThreshold;

        return new SessionExtensionCalculation(
            EffectiveBaseTimeUtc: effectiveBase,
            NewScheduledEndTimeUtc: newScheduledEnd,
            AdditionalMinutes: additionalMinutes,
            AdditionalCharge: additionalCharge,
            NewTotalAmount: newTotalAmount,
            ShouldResetFiveMinuteWarning: shouldResetWarning);
    }

    public static SessionExtensionCalculation ApplyExtension(
        GameSession session,
        DateTime utcNow,
        int additionalMinutes,
        decimal hourlyRate)
    {
        ArgumentNullException.ThrowIfNull(session);

        var calculation = CalculateExtension(
            session.ScheduledEndTimeUtc,
            utcNow,
            additionalMinutes,
            hourlyRate,
            session.TotalAmount);

        session.ScheduledEndTimeUtc = calculation.NewScheduledEndTimeUtc;
        session.TotalAmount = calculation.NewTotalAmount;

        if (calculation.ShouldResetFiveMinuteWarning)
        {
            session.FiveMinuteWarningSent = false;

            if (session.Pod is { Status: PodStatus.EndingSoon })
            {
                session.Pod.Status = PodStatus.Active;
            }
        }

        return calculation;
    }
}
