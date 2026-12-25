using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RespawnHub.Api.Data;
using RespawnHub.Api.Hubs;
using RespawnHub.Api.Services;
using RespawnHub.Shared.Constants;
using RespawnHub.Shared.Enums;

namespace RespawnHub.Api.Endpoints;

public static class ExtensionRequestEndpoints
{
    public static IEndpointRouteBuilder MapExtensionRequestEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(ApiRoutes.ExtensionRequests.Base, GetExtensionRequestsAsync);
        app.MapPost(ApiRoutes.ExtensionRequests.ApproveTemplate, ApproveExtensionRequestAsync);
        app.MapPost(ApiRoutes.ExtensionRequests.DeclineTemplate, DeclineExtensionRequestAsync);

        return app;
    }

    private static async Task<IResult> GetExtensionRequestsAsync(
        string? branchId,
        RespawnDbContext db,
        CancellationToken ct)
    {
        var branchFilter = LoungeMapping.NormalizeBranchFilter(branchId);

        var query = db.ExtensionRequests.AsNoTracking()
            .Include(r => r.Pod)
            .AsQueryable();

        if (branchFilter is not null)
        {
            query = query.Where(r => r.BranchId.ToLower() == branchFilter);
        }

        var items = await query
            .OrderByDescending(r => r.CreatedAtUtc)
            .ToListAsync(ct);

        var result = items
            .OrderBy(r => r.Status == ExtensionRequestStatus.Pending ? 0 : 1)
            .ThenByDescending(r => r.CreatedAtUtc)
            .Select(r => LoungeMapping.ToExtensionRequestDto(
                r,
                r.Pod?.Name ?? "Unknown Pod",
                r.Pod?.QrSlug ?? string.Empty))
            .ToList();

        return Results.Ok(result);
    }

    private static async Task<IResult> ApproveExtensionRequestAsync(
        Guid id,
        RespawnDbContext db,
        IHubContext<LoungeHub, ILoungeHubClient> hub,
        CancellationToken ct)
    {
        var request = await db.ExtensionRequests
            .Include(r => r.Pod)
            .Include(r => r.GameSession)
                .ThenInclude(s => s!.Orders)
            .FirstOrDefaultAsync(r => r.Id == id, ct);

        if (request is null || request.Pod is null || request.GameSession is null)
        {
            return Results.NotFound(new { error = $"Extension request '{id}' was not found." });
        }

        if (request.Status != ExtensionRequestStatus.Pending)
        {
            return Results.Conflict(new { error = $"Extension request is already {request.Status}." });
        }

        if (request.GameSession.Status != SessionStatus.Active)
        {
            return Results.Conflict(new { error = "Cannot approve extension because the gaming session is no longer active." });
        }

        var utcNow = DateTime.UtcNow;
        var session = request.GameSession;
        var pod = request.Pod;

        var currentEndUtc = LoungeMapping.EnsureUtc(session.ScheduledEndTimeUtc);
        var extensionBase = currentEndUtc > utcNow ? currentEndUtc : utcNow;

        session.ScheduledEndTimeUtc = DateTime.SpecifyKind(
            extensionBase.AddMinutes(request.RequestedMinutes),
            DateTimeKind.Utc);
        session.TotalAmount += LoungeMapping.CalculateProratedCost(pod.HourlyRate, request.RequestedMinutes);

        if (session.ScheduledEndTimeUtc - utcNow > TimeSpan.FromMinutes(5))
        {
            session.FiveMinuteWarningSent = false;
            if (pod.Status == PodStatus.EndingSoon || pod.Status == PodStatus.Available)
            {
                pod.Status = PodStatus.Active;
            }
        }

        request.Status = ExtensionRequestStatus.Approved;
        request.ResolvedAtUtc = utcNow;

        await db.SaveChangesAsync(ct);

        var extDto = LoungeMapping.ToExtensionRequestDto(request, pod.Name, pod.QrSlug);
        var podDto = LoungeMapping.ToPodDto(pod, session, session.Orders, utcNow);

        await hub.BroadcastExtensionResolvedAsync(extDto);
        await hub.BroadcastPodStatusChangedAsync(LoungeMapping.ToPodStatusChangedDto(podDto, utcNow));
        await hub.BroadcastCountdownSyncAsync(LoungeMapping.ToCountdownSyncDto(pod, session, utcNow));

        return Results.Ok(extDto);
    }

    private static async Task<IResult> DeclineExtensionRequestAsync(
        Guid id,
        RespawnDbContext db,
        IHubContext<LoungeHub, ILoungeHubClient> hub,
        CancellationToken ct)
    {
        var request = await db.ExtensionRequests
            .Include(r => r.Pod)
            .FirstOrDefaultAsync(r => r.Id == id, ct);

        if (request is null || request.Pod is null)
        {
            return Results.NotFound(new { error = $"Extension request '{id}' was not found." });
        }

        if (request.Status != ExtensionRequestStatus.Pending)
        {
            return Results.Conflict(new { error = $"Extension request is already {request.Status}." });
        }

        var utcNow = DateTime.UtcNow;
        request.Status = ExtensionRequestStatus.Declined;
        request.ResolvedAtUtc = utcNow;

        await db.SaveChangesAsync(ct);

        var extDto = LoungeMapping.ToExtensionRequestDto(request, request.Pod.Name, request.Pod.QrSlug);
        await hub.BroadcastExtensionResolvedAsync(extDto);

        return Results.Ok(extDto);
    }
}
