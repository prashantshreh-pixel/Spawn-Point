using RespawnHub.Api.Data.Entities;
using RespawnHub.Api.IoT;
using RespawnHub.Api.Services;
using RespawnHub.Shared.Enums;
using Xunit;

namespace RespawnHub.Tests;

public sealed class ExtensionMathTests
{
    [Theory]
    [InlineData(30, 12.00, 12.00, 6.00, 18.00)]
    [InlineData(60, 12.00, 12.00, 12.00, 24.00)]
    [InlineData(30, 15.00, 15.00, 7.50, 22.50)]
    [InlineData(60, 11.00, 5.50, 11.00, 16.50)]
    [InlineData(30, 9.00, 9.00, 4.50, 13.50)]
    public void CalculateExtension_Plus30mAndPlus1h_AdvancesScheduledEndAndProratesRate(
        int additionalMinutes,
        decimal hourlyRate,
        decimal initialTotal,
        decimal expectedAdditionalCharge,
        decimal expectedNewTotal)
    {
        var utcNow = new DateTime(2026, 12, 25, 10, 40, 0, DateTimeKind.Utc);
        var currentEndUtc = new DateTime(2026, 12, 25, 11, 0, 0, DateTimeKind.Utc);

        var calc = SessionTimerLogic.CalculateExtension(
            currentEndUtc,
            utcNow,
            additionalMinutes,
            hourlyRate,
            initialTotal);

        Assert.Equal(currentEndUtc, calc.EffectiveBaseTimeUtc);
        Assert.Equal(currentEndUtc.AddMinutes(additionalMinutes), calc.NewScheduledEndTimeUtc);
        Assert.Equal(additionalMinutes, calc.AdditionalMinutes);
        Assert.Equal(expectedAdditionalCharge, calc.AdditionalCharge);
        Assert.Equal(expectedNewTotal, calc.NewTotalAmount);
        Assert.True(calc.ShouldResetFiveMinuteWarning);
    }

    [Theory]
    [InlineData(30, 9.99, 5.00)]   // 4.995 -> 5.00 (AwayFromZero)
    [InlineData(30, 11.55, 5.78)]  // 5.775 -> 5.78 (AwayFromZero)
    [InlineData(20, 10.00, 3.33)]  // 3.3333... -> 3.33
    [InlineData(40, 10.00, 6.67)]  // 6.6666... -> 6.67
    [InlineData(15, 10.00, 2.50)]  // exact quarter hour
    [InlineData(30, 0.00, 0.00)]   // free promotional pod
    public void CalculateExtension_ProrationRounding_MatchesAwayFromZeroAndApiMapping(
        int additionalMinutes,
        decimal hourlyRate,
        decimal expectedCharge)
    {
        var utcNow = new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);
        var currentEndUtc = utcNow.AddMinutes(15);

        var calc = SessionTimerLogic.CalculateExtension(
            currentEndUtc,
            utcNow,
            additionalMinutes,
            hourlyRate,
            currentTotalAmount: 10.00m);

        var apiProrated = LoungeMapping.CalculateProratedCost(hourlyRate, additionalMinutes);

        Assert.Equal(expectedCharge, calc.AdditionalCharge);
        Assert.Equal(expectedCharge, apiProrated);
        Assert.Equal(10.00m + expectedCharge, calc.NewTotalAmount);
    }

    [Fact]
    public void CalculateExtension_AtExactExpiryBoundary_ExtendsFromUtcNow()
    {
        var boundaryUtc = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);

        var calc = SessionTimerLogic.CalculateExtension(
            currentScheduledEndUtc: boundaryUtc,
            utcNow: boundaryUtc,
            additionalMinutes: 30,
            hourlyRate: 12.00m,
            currentTotalAmount: 12.00m);

        Assert.Equal(boundaryUtc, calc.EffectiveBaseTimeUtc);
        Assert.Equal(boundaryUtc.AddMinutes(30), calc.NewScheduledEndTimeUtc);
        Assert.Equal(6.00m, calc.AdditionalCharge);
        Assert.Equal(18.00m, calc.NewTotalAmount);
        Assert.True(calc.ShouldResetFiveMinuteWarning);
    }

    [Fact]
    public void CalculateExtension_PastExpiryBoundary_ExtendsFromUtcNowNotStaleEndTime()
    {
        var staleEndUtc = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
        var utcNow = staleEndUtc.AddMinutes(8);

        var calc = SessionTimerLogic.CalculateExtension(
            currentScheduledEndUtc: staleEndUtc,
            utcNow: utcNow,
            additionalMinutes: 60,
            hourlyRate: 14.00m,
            currentTotalAmount: 14.00m);

        Assert.Equal(utcNow, calc.EffectiveBaseTimeUtc);
        Assert.Equal(utcNow.AddMinutes(60), calc.NewScheduledEndTimeUtc);
        Assert.Equal(14.00m, calc.AdditionalCharge);
        Assert.Equal(28.00m, calc.NewTotalAmount);
        Assert.True(calc.ShouldResetFiveMinuteWarning);
    }

    [Fact]
    public void CalculateExtension_ShouldResetFiveMinuteWarning_OnlyWhenNewRemainingStrictlyExceedsFiveMinutes()
    {
        var utcNow = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);

        // Extending from 02:00 remaining by +3m -> exact 05:00 remaining -> false
        var exactFive = SessionTimerLogic.CalculateExtension(
            utcNow.AddMinutes(2),
            utcNow,
            additionalMinutes: 3,
            hourlyRate: 12.00m,
            currentTotalAmount: 12.00m);

        // Extending from 02:01 remaining by +3m -> 05:01 remaining -> true
        var overFive = SessionTimerLogic.CalculateExtension(
            utcNow.AddMinutes(2).AddSeconds(1),
            utcNow,
            additionalMinutes: 3,
            hourlyRate: 12.00m,
            currentTotalAmount: 12.00m);

        Assert.False(exactFive.ShouldResetFiveMinuteWarning);
        Assert.True(overFive.ShouldResetFiveMinuteWarning);
    }

    [Fact]
    public void ApplyExtension_UpdatesSessionEndAmountWarningFlagAndRestoresPodStatusFromEndingSoon()
    {
        var utcNow = new DateTime(2026, 12, 25, 15, 57, 0, DateTimeKind.Utc);
        var endUtc = new DateTime(2026, 12, 25, 16, 0, 0, DateTimeKind.Utc);

        var pod = new Pod
        {
            Id = Guid.NewGuid(),
            BranchId = "main",
            LocationId = "floor-1",
            Name = "Pod 1",
            HourlyRate = 12.00m,
            Status = PodStatus.EndingSoon
        };

        var session = new GameSession
        {
            Id = Guid.NewGuid(),
            BranchId = "main",
            LocationId = "floor-1",
            PodId = pod.Id,
            Pod = pod,
            StartTimeUtc = endUtc.AddHours(-1),
            ScheduledEndTimeUtc = endUtc,
            Status = SessionStatus.Active,
            TotalAmount = 12.00m,
            FiveMinuteWarningSent = true
        };

        var calc = SessionTimerLogic.ApplyExtension(session, utcNow, additionalMinutes: 30, hourlyRate: pod.HourlyRate);

        Assert.Equal(endUtc.AddMinutes(30), session.ScheduledEndTimeUtc);
        Assert.Equal(18.00m, session.TotalAmount);
        Assert.False(session.FiveMinuteWarningSent);
        Assert.Equal(PodStatus.Active, pod.Status);
        Assert.Equal(6.00m, calc.AdditionalCharge);
    }

    [Theory]
    [InlineData(0, 12.00, 12.00)]
    [InlineData(-30, 12.00, 12.00)]
    [InlineData(30, -1.00, 12.00)]
    [InlineData(30, 12.00, -5.00)]
    public void CalculateExtension_InvalidInputs_ThrowsArgumentOutOfRangeException(
        int additionalMinutes,
        decimal hourlyRate,
        decimal currentTotalAmount)
    {
        var utcNow = new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SessionTimerLogic.CalculateExtension(
                utcNow.AddMinutes(30),
                utcNow,
                additionalMinutes,
                hourlyRate,
                currentTotalAmount));
    }
}
