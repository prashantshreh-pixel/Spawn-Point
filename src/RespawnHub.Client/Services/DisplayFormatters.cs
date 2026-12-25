using System.Globalization;
using RespawnHub.Shared.Enums;

namespace RespawnHub.Client.Services;

public static class DisplayFormatters
{
    private static readonly CultureInfo UsCulture = CultureInfo.GetCultureInfo("en-US");

    public static string Currency(decimal amount) => amount.ToString("C2", UsCulture);

    public static string ConsoleLabel(ConsoleType consoleType) => consoleType switch
    {
        ConsoleType.PS5 => "PS5",
        ConsoleType.XboxSeriesX => "Xbox Series X",
        ConsoleType.NintendoSwitch => "Nintendo Switch",
        ConsoleType.GamingPC => "Gaming PC",
        _ => consoleType.ToString()
    };

    public static string ConsoleBadgeClass(ConsoleType consoleType) => consoleType switch
    {
        ConsoleType.PS5 => "badge badge-console-ps5",
        ConsoleType.XboxSeriesX => "badge badge-console-xbox",
        ConsoleType.NintendoSwitch => "badge badge-console-switch",
        ConsoleType.GamingPC => "badge badge-console-pc",
        _ => "badge badge-maintenance"
    };

    public static string PodStatusLabel(PodStatus status) => status switch
    {
        PodStatus.Available => "Available",
        PodStatus.Active => "Active",
        PodStatus.EndingSoon => "Ending Soon",
        PodStatus.Maintenance => "Maintenance",
        _ => status.ToString()
    };

    public static string PodStatusBadgeClass(PodStatus status) => status switch
    {
        PodStatus.Available => "badge badge-available",
        PodStatus.Active => "badge badge-active",
        PodStatus.EndingSoon => "badge badge-ending",
        PodStatus.Maintenance => "badge badge-maintenance",
        _ => "badge badge-maintenance"
    };

    public static string OrderStatusBadgeClass(OrderStatus status) => status switch
    {
        OrderStatus.Pending => "badge badge-amber",
        OrderStatus.Preparing => "badge badge-active",
        OrderStatus.Delivered => "badge badge-available",
        OrderStatus.Cancelled => "badge badge-maintenance",
        _ => "badge badge-maintenance"
    };

    public static string ExtensionStatusBadgeClass(ExtensionRequestStatus status) => status switch
    {
        ExtensionRequestStatus.Pending => "badge badge-amber",
        ExtensionRequestStatus.Approved => "badge badge-available",
        ExtensionRequestStatus.Declined => "badge badge-ending",
        _ => "badge badge-maintenance"
    };

    public static string FormatCountdown(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero)
        {
            return "00:00";
        }

        var totalSeconds = (int)Math.Ceiling(remaining.TotalSeconds);
        var ts = TimeSpan.FromSeconds(totalSeconds);
        if (ts.TotalHours >= 1)
        {
            var hours = (int)ts.TotalHours;
            return $"{hours:00}:{ts.Minutes:00}:{ts.Seconds:00}";
        }

        return $"{ts.Minutes:00}:{ts.Seconds:00}";
    }

    public static string FormatLocalClock(DateTime utcTime)
    {
        var utc = utcTime.Kind == DateTimeKind.Utc
            ? utcTime
            : DateTime.SpecifyKind(utcTime, DateTimeKind.Utc);
        return utc.ToLocalTime().ToString("h:mm tt", UsCulture);
    }

    public static string FormatDurationLabel(int minutes)
    {
        if (minutes % 60 == 0 && minutes >= 60)
        {
            var hrs = minutes / 60;
            return $"{hrs}h";
        }

        return $"{minutes}m";
    }

    public static decimal EstimateExtensionCost(decimal hourlyRate, int additionalMinutes)
    {
        return Math.Round(hourlyRate * (additionalMinutes / 60m), 2, MidpointRounding.AwayFromZero);
    }

    public static DateTime EnsureUtc(DateTime value)
    {
        return value.Kind == DateTimeKind.Utc
            ? value
            : DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }
}
