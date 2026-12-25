using Microsoft.EntityFrameworkCore;
using RespawnHub.Api.Data;
using RespawnHub.Api.Services;
using RespawnHub.Shared.Constants;
using RespawnHub.Shared.Dtos;
using RespawnHub.Shared.Enums;

namespace RespawnHub.Api.Endpoints;

public static class DashboardEndpoints
{
    public static IEndpointRouteBuilder MapDashboardEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(ApiRoutes.Dashboard.Base, GetDashboardAsync);
        return app;
    }

    private static async Task<IResult> GetDashboardAsync(
        string? branchId,
        RespawnDbContext db,
        CancellationToken ct)
    {
        var utcNow = DateTime.UtcNow;
        var branchFilter = LoungeMapping.NormalizeBranchFilter(branchId);

        var podBranches = await db.Pods.AsNoTracking()
            .Select(p => p.BranchId)
            .Distinct()
            .ToListAsync(ct);

        var availableBranches = podBranches
            .Where(b => !string.IsNullOrWhiteSpace(b))
            .Select(b => b.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(b => b, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (availableBranches.Count == 0)
        {
            availableBranches.Add(RespawnDbSeeder.DefaultBranchId);
        }

        var podsQuery = db.Pods.AsNoTracking();
        if (branchFilter is not null)
        {
            podsQuery = podsQuery.Where(p => p.BranchId.ToLower() == branchFilter);
        }

        var pods = await podsQuery
            .OrderBy(p => p.BranchId)
            .ThenBy(p => p.Name)
            .ToListAsync(ct);

        var podLookup = pods.ToDictionary(p => p.Id);
        var podIds = podLookup.Keys.ToList();

        var activeSessions = await db.GameSessions.AsNoTracking()
            .Where(s => podIds.Contains(s.PodId) && s.Status == SessionStatus.Active)
            .Include(s => s.Orders)
            .ToListAsync(ct);

        var sessionByPod = activeSessions
            .GroupBy(s => s.PodId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.StartTimeUtc).First());

        var podDtos = pods.Select(pod =>
        {
            sessionByPod.TryGetValue(pod.Id, out var session);
            return LoungeMapping.ToPodDto(pod, session, session?.Orders, utcNow);
        }).ToList();

        var ordersQuery = db.PodOrders.AsNoTracking()
            .Include(o => o.Pod)
            .AsQueryable();

        if (branchFilter is not null)
        {
            ordersQuery = ordersQuery.Where(o => o.BranchId.ToLower() == branchFilter);
        }

        var orders = await ordersQuery
            .OrderByDescending(o => o.CreatedAtUtc)
            .Take(100)
            .ToListAsync(ct);

        var orderDtos = orders.Select(o =>
        {
            var podName = o.Pod?.Name ?? (podLookup.TryGetValue(o.PodId, out var pod) ? pod.Name : "Unknown Pod");
            return LoungeMapping.ToPodOrderDto(o, podName);
        }).ToList();

        var extQuery = db.ExtensionRequests.AsNoTracking()
            .Include(r => r.Pod)
            .Where(r => r.Status == ExtensionRequestStatus.Pending);

        if (branchFilter is not null)
        {
            extQuery = extQuery.Where(r => r.BranchId.ToLower() == branchFilter);
        }

        var pendingExt = await extQuery
            .OrderBy(r => r.CreatedAtUtc)
            .ToListAsync(ct);

        var extDtos = pendingExt.Select(r =>
        {
            var podName = r.Pod?.Name ?? (podLookup.TryGetValue(r.PodId, out var pod) ? pod.Name : "Unknown Pod");
            var qrSlug = r.Pod?.QrSlug ?? (podLookup.TryGetValue(r.PodId, out var p2) ? p2.QrSlug : string.Empty);
            return LoungeMapping.ToExtensionRequestDto(r, podName, qrSlug);
        }).ToList();

        var snapshot = new AdminDashboardDto
        {
            SelectedBranchId = branchFilter,
            AvailableBranches = availableBranches,
            Pods = podDtos,
            ActiveOrders = orderDtos,
            PendingExtensionRequests = extDtos,
            ServerUtcNow = utcNow
        };

        return Results.Ok(snapshot);
    }
}
