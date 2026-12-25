using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using RespawnHub.Api.Data;
using RespawnHub.Api.Data.Entities;
using RespawnHub.Shared.Dtos;
using RespawnHub.Shared.Enums;

namespace RespawnHub.Api.Services;

public static partial class LoungeMapping
{
    public static string NormalizeBranchId(string? branchId) =>
        string.IsNullOrWhiteSpace(branchId) ? RespawnDbSeeder.DefaultBranchId : branchId.Trim().ToLowerInvariant();

    public static string NormalizeLocationId(string? locationId) =>
        string.IsNullOrWhiteSpace(locationId) ? RespawnDbSeeder.DefaultLocationId : locationId.Trim().ToLowerInvariant();

    public static string? NormalizeBranchFilter(string? branchId)
    {
        if (string.IsNullOrWhiteSpace(branchId))
        {
            return null;
        }

        var trimmed = branchId.Trim().ToLowerInvariant();
        return trimmed == "all" ? null : trimmed;
    }

    public static string FormatDefaultMqttTopic(string branchId, Guid podId)
    {
        var normalizedBranch = NormalizeBranchId(branchId);
        return $"lounge/{normalizedBranch}/pod/{podId:D}/tv/power";
    }

    public static decimal CalculateProratedCost(decimal hourlyRate, int minutes) =>
        Math.Round(hourlyRate * (minutes / 60m), 2, MidpointRounding.AwayFromZero);

    public static string Slugify(string input)
    {
        var lower = input.Trim().ToLowerInvariant();
        var slug = NonAlphanumericRegex().Replace(lower, "-").Trim('-');
        return string.IsNullOrWhiteSpace(slug) ? $"pod-{Guid.NewGuid().ToString("N")[..6]}" : slug;
    }

    public static async Task<string> EnsureUniqueQrSlugAsync(
        RespawnDbContext db,
        string? requestedSlug,
        string fallbackName,
        Guid? excludePodId = null,
        CancellationToken cancellationToken = default)
    {
        var baseSlug = Slugify(string.IsNullOrWhiteSpace(requestedSlug) ? fallbackName : requestedSlug);
        var candidate = baseSlug;
        var suffix = 2;

        while (await db.Pods.AnyAsync(
            p => p.QrSlug.ToLower() == candidate && (!excludePodId.HasValue || p.Id != excludePodId.Value),
            cancellationToken))
        {
            candidate = $"{baseSlug}-{suffix}";
            suffix++;
        }

        return candidate;
    }

    public static ActiveSessionDto ToActiveSessionDto(
        GameSession session,
        string podName,
        decimal hourlyRate,
        IEnumerable<PodOrder>? orders,
        DateTime utcNow)
    {
        var ordersTotal = orders?
            .Where(o => o.Status != OrderStatus.Cancelled)
            .Sum(o => o.TotalPrice) ?? 0m;

        return new ActiveSessionDto
        {
            Id = session.Id,
            BranchId = session.BranchId,
            LocationId = session.LocationId,
            PodId = session.PodId,
            PodName = podName,
            StartTimeUtc = EnsureUtc(session.StartTimeUtc),
            ScheduledEndTimeUtc = EnsureUtc(session.ScheduledEndTimeUtc),
            ActualEndTimeUtc = session.ActualEndTimeUtc.HasValue ? EnsureUtc(session.ActualEndTimeUtc.Value) : null,
            Status = session.Status,
            HourlyRate = hourlyRate,
            TotalAmount = session.TotalAmount,
            OrdersTotal = ordersTotal,
            TabTotal = session.TotalAmount + ordersTotal,
            FiveMinuteWarningSent = session.FiveMinuteWarningSent,
            ServerUtcNow = utcNow
        };
    }

    public static PodDto ToPodDto(
        Pod pod,
        GameSession? activeSession,
        IEnumerable<PodOrder>? activeSessionOrders,
        DateTime utcNow)
    {
        ActiveSessionDto? sessionDto = activeSession is null
            ? null
            : ToActiveSessionDto(activeSession, pod.Name, pod.HourlyRate, activeSessionOrders, utcNow);

        return new PodDto
        {
            Id = pod.Id,
            BranchId = pod.BranchId,
            LocationId = pod.LocationId,
            Name = pod.Name,
            ConsoleType = pod.ConsoleType,
            HourlyRate = pod.HourlyRate,
            MqttTopic = pod.MqttTopic,
            QrSlug = pod.QrSlug,
            Status = pod.Status,
            ActiveSession = sessionDto,
            CurrentTabTotal = sessionDto?.TabTotal ?? 0m
        };
    }

    public static PodStatusChangedDto ToPodStatusChangedDto(PodDto podDto, DateTime utcNow) =>
        new()
        {
            PodId = podDto.Id,
            BranchId = podDto.BranchId,
            LocationId = podDto.LocationId,
            PodName = podDto.Name,
            QrSlug = podDto.QrSlug,
            Status = podDto.Status,
            ActiveSession = podDto.ActiveSession,
            CurrentTabTotal = podDto.CurrentTabTotal,
            ServerUtcNow = utcNow
        };

    public static CountdownSyncDto ToCountdownSyncDto(Pod pod, GameSession session, DateTime utcNow)
    {
        var remaining = (int)Math.Max(0, Math.Floor((EnsureUtc(session.ScheduledEndTimeUtc) - utcNow).TotalSeconds));
        return new CountdownSyncDto
        {
            PodId = pod.Id,
            GameSessionId = session.Id,
            BranchId = pod.BranchId,
            PodStatus = pod.Status,
            StartTimeUtc = EnsureUtc(session.StartTimeUtc),
            ScheduledEndTimeUtc = EnsureUtc(session.ScheduledEndTimeUtc),
            RemainingSeconds = remaining,
            FiveMinuteWarningSent = session.FiveMinuteWarningSent,
            ServerUtcNow = utcNow
        };
    }

    public static MenuItemDto ToMenuItemDto(MenuItem item) =>
        new()
        {
            Id = item.Id,
            BranchId = item.BranchId,
            LocationId = item.LocationId,
            Name = item.Name,
            Category = item.Category,
            Price = item.Price,
            IsAvailable = item.IsAvailable,
            Description = item.Description
        };

    public static PodOrderDto ToPodOrderDto(PodOrder order, string podName) =>
        new()
        {
            Id = order.Id,
            BranchId = order.BranchId,
            LocationId = order.LocationId,
            PodId = order.PodId,
            PodName = podName,
            GameSessionId = order.GameSessionId,
            MenuItemId = order.MenuItemId,
            ItemName = order.ItemName,
            Quantity = order.Quantity,
            UnitPrice = order.UnitPrice,
            TotalPrice = order.TotalPrice,
            Notes = order.Notes,
            Status = order.Status,
            CreatedAtUtc = EnsureUtc(order.CreatedAtUtc)
        };

    public static ExtensionRequestDto ToExtensionRequestDto(ExtensionRequest request, string podName, string qrSlug) =>
        new()
        {
            Id = request.Id,
            BranchId = request.BranchId,
            LocationId = request.LocationId,
            PodId = request.PodId,
            PodName = podName,
            QrSlug = qrSlug,
            GameSessionId = request.GameSessionId,
            RequestedMinutes = request.RequestedMinutes,
            EstimatedAdditionalCost = request.EstimatedAdditionalCost,
            Status = request.Status,
            CreatedAtUtc = EnsureUtc(request.CreatedAtUtc),
            ResolvedAtUtc = request.ResolvedAtUtc.HasValue ? EnsureUtc(request.ResolvedAtUtc.Value) : null
        };

    public static DateTime EnsureUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    [GeneratedRegex("[^a-z0-9]+", RegexOptions.Compiled)]
    private static partial Regex NonAlphanumericRegex();
}
