using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RespawnHub.Api.Data;
using RespawnHub.Api.Data.Entities;
using RespawnHub.Api.Hubs;
using RespawnHub.Api.Services;
using RespawnHub.Shared.Constants;
using RespawnHub.Shared.Dtos;
using RespawnHub.Shared.Enums;

namespace RespawnHub.Api.Endpoints;

public static class PodEndpoints
{
    public static IEndpointRouteBuilder MapPodEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(ApiRoutes.Pods.Base, GetPodsAsync);
        app.MapGet(ApiRoutes.Pods.ByIdTemplate, GetPodByIdAsync);
        app.MapPost(ApiRoutes.Pods.Base, CreatePodAsync);
        app.MapPut(ApiRoutes.Pods.ByIdTemplate, UpdatePodAsync);
        app.MapDelete(ApiRoutes.Pods.ByIdTemplate, DeletePodAsync);
        app.MapGet(ApiRoutes.Pods.QrStateTemplate, GetPodQrStateAsync);
        app.MapPost(ApiRoutes.Pods.QrExtensionRequestsTemplate, CreateQrExtensionRequestAsync);

        return app;
    }

    private static async Task<IResult> GetPodsAsync(
        string? branchId,
        RespawnDbContext db,
        CancellationToken ct)
    {
        var utcNow = DateTime.UtcNow;
        var branchFilter = LoungeMapping.NormalizeBranchFilter(branchId);

        var podsQuery = db.Pods.AsNoTracking();
        if (branchFilter is not null)
        {
            podsQuery = podsQuery.Where(p => p.BranchId.ToLower() == branchFilter);
        }

        var pods = await podsQuery
            .OrderBy(p => p.BranchId)
            .ThenBy(p => p.Name)
            .ToListAsync(ct);

        var podIds = pods.Select(p => p.Id).ToList();
        var activeSessions = await db.GameSessions.AsNoTracking()
            .Where(s => podIds.Contains(s.PodId) && s.Status == SessionStatus.Active)
            .Include(s => s.Orders)
            .ToListAsync(ct);

        var sessionByPod = activeSessions
            .GroupBy(s => s.PodId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.StartTimeUtc).First());

        var result = pods.Select(pod =>
        {
            sessionByPod.TryGetValue(pod.Id, out var session);
            return LoungeMapping.ToPodDto(pod, session, session?.Orders, utcNow);
        }).ToList();

        return Results.Ok(result);
    }

    private static async Task<IResult> GetPodByIdAsync(
        Guid id,
        RespawnDbContext db,
        CancellationToken ct)
    {
        var utcNow = DateTime.UtcNow;
        var pod = await db.Pods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
        if (pod is null)
        {
            return Results.NotFound(new { error = $"Pod '{id}' was not found." });
        }

        var activeSession = await db.GameSessions.AsNoTracking()
            .Where(s => s.PodId == pod.Id && s.Status == SessionStatus.Active)
            .Include(s => s.Orders)
            .OrderByDescending(s => s.StartTimeUtc)
            .FirstOrDefaultAsync(ct);

        return Results.Ok(LoungeMapping.ToPodDto(pod, activeSession, activeSession?.Orders, utcNow));
    }

    private static async Task<IResult> CreatePodAsync(
        CreatePodRequest request,
        RespawnDbContext db,
        IHubContext<LoungeHub, ILoungeHubClient> hub,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Results.BadRequest(new { error = "Pod name is required." });
        }

        if (request.HourlyRate < 0)
        {
            return Results.BadRequest(new { error = "Hourly rate cannot be negative." });
        }

        var utcNow = DateTime.UtcNow;
        var podId = Guid.NewGuid();
        var branchId = LoungeMapping.NormalizeBranchId(request.BranchId);
        var locationId = LoungeMapping.NormalizeLocationId(request.LocationId);
        var qrSlug = await LoungeMapping.EnsureUniqueQrSlugAsync(db, request.QrSlug, request.Name, null, ct);
        var mqttTopic = string.IsNullOrWhiteSpace(request.MqttTopic)
            ? LoungeMapping.FormatDefaultMqttTopic(branchId, podId)
            : request.MqttTopic.Trim();

        var pod = new Pod
        {
            Id = podId,
            BranchId = branchId,
            LocationId = locationId,
            Name = request.Name.Trim(),
            ConsoleType = request.ConsoleType,
            HourlyRate = Math.Round(request.HourlyRate, 2, MidpointRounding.AwayFromZero),
            QrSlug = qrSlug,
            MqttTopic = mqttTopic,
            Status = request.Status
        };

        db.Pods.Add(pod);
        await db.SaveChangesAsync(ct);

        var dto = LoungeMapping.ToPodDto(pod, null, null, utcNow);
        await hub.BroadcastPodStatusChangedAsync(LoungeMapping.ToPodStatusChangedDto(dto, utcNow));

        return Results.Created(ApiRoutes.Pods.ById(pod.Id), dto);
    }

    private static async Task<IResult> UpdatePodAsync(
        Guid id,
        UpdatePodRequest request,
        RespawnDbContext db,
        IHubContext<LoungeHub, ILoungeHubClient> hub,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Results.BadRequest(new { error = "Pod name is required." });
        }

        if (request.HourlyRate < 0)
        {
            return Results.BadRequest(new { error = "Hourly rate cannot be negative." });
        }

        var pod = await db.Pods.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (pod is null)
        {
            return Results.NotFound(new { error = $"Pod '{id}' was not found." });
        }

        var utcNow = DateTime.UtcNow;
        var branchId = LoungeMapping.NormalizeBranchId(request.BranchId);
        var locationId = LoungeMapping.NormalizeLocationId(request.LocationId);

        pod.BranchId = branchId;
        pod.LocationId = locationId;
        pod.Name = request.Name.Trim();
        pod.ConsoleType = request.ConsoleType;
        pod.HourlyRate = Math.Round(request.HourlyRate, 2, MidpointRounding.AwayFromZero);
        pod.QrSlug = await LoungeMapping.EnsureUniqueQrSlugAsync(db, request.QrSlug, pod.Name, pod.Id, ct);
        pod.MqttTopic = string.IsNullOrWhiteSpace(request.MqttTopic)
            ? LoungeMapping.FormatDefaultMqttTopic(branchId, pod.Id)
            : request.MqttTopic.Trim();
        pod.Status = request.Status;

        await db.SaveChangesAsync(ct);

        var activeSession = await db.GameSessions.AsNoTracking()
            .Where(s => s.PodId == pod.Id && s.Status == SessionStatus.Active)
            .Include(s => s.Orders)
            .OrderByDescending(s => s.StartTimeUtc)
            .FirstOrDefaultAsync(ct);

        var dto = LoungeMapping.ToPodDto(pod, activeSession, activeSession?.Orders, utcNow);
        await hub.BroadcastPodStatusChangedAsync(LoungeMapping.ToPodStatusChangedDto(dto, utcNow));

        return Results.Ok(dto);
    }

    private static async Task<IResult> DeletePodAsync(
        Guid id,
        RespawnDbContext db,
        CancellationToken ct)
    {
        var pod = await db.Pods.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (pod is null)
        {
            return Results.NotFound(new { error = $"Pod '{id}' was not found." });
        }

        var hasActiveSession = await db.GameSessions.AnyAsync(
            s => s.PodId == id && s.Status == SessionStatus.Active,
            ct);

        if (hasActiveSession)
        {
            return Results.Conflict(new { error = "Cannot delete a pod while a gaming session is active. End the session first." });
        }

        db.Pods.Remove(pod);
        await db.SaveChangesAsync(ct);

        return Results.NoContent();
    }

    private static async Task<IResult> GetPodQrStateAsync(
        string qrSlug,
        RespawnDbContext db,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(qrSlug))
        {
            return Results.BadRequest(new { error = "QR slug is required." });
        }

        var utcNow = DateTime.UtcNow;
        var normalizedSlug = qrSlug.Trim().ToLowerInvariant();

        var pod = await db.Pods.AsNoTracking()
            .FirstOrDefaultAsync(p => p.QrSlug.ToLower() == normalizedSlug, ct);

        if (pod is null)
        {
            return Results.NotFound(new { error = $"No pod found for QR slug '{qrSlug}'." });
        }

        var activeSession = await db.GameSessions.AsNoTracking()
            .Where(s => s.PodId == pod.Id && s.Status == SessionStatus.Active)
            .OrderByDescending(s => s.StartTimeUtc)
            .FirstOrDefaultAsync(ct);

        var sessionOrders = new List<PodOrder>();
        var extensionRequests = new List<ExtensionRequest>();

        if (activeSession is not null)
        {
            sessionOrders = await db.PodOrders.AsNoTracking()
                .Where(o => o.GameSessionId == activeSession.Id)
                .OrderByDescending(o => o.CreatedAtUtc)
                .ToListAsync(ct);

            extensionRequests = await db.ExtensionRequests.AsNoTracking()
                .Where(r => r.GameSessionId == activeSession.Id)
                .OrderByDescending(r => r.CreatedAtUtc)
                .ToListAsync(ct);
        }

        var branchLower = pod.BranchId.ToLowerInvariant();
        var menuItems = await db.MenuItems.AsNoTracking()
            .Where(m => m.IsAvailable && m.BranchId.ToLower() == branchLower)
            .OrderBy(m => m.Category)
            .ThenBy(m => m.Name)
            .ToListAsync(ct);

        if (menuItems.Count == 0)
        {
            menuItems = await db.MenuItems.AsNoTracking()
                .Where(m => m.IsAvailable)
                .OrderBy(m => m.Category)
                .ThenBy(m => m.Name)
                .ToListAsync(ct);
        }

        var podDto = LoungeMapping.ToPodDto(pod, activeSession, sessionOrders, utcNow);
        var gamingAmount = activeSession?.TotalAmount ?? 0m;
        var ordersTotal = sessionOrders
            .Where(o => o.Status != OrderStatus.Cancelled)
            .Sum(o => o.TotalPrice);

        var qrState = new PodQrStateDto
        {
            Pod = podDto,
            ActiveSession = podDto.ActiveSession,
            SessionOrders = sessionOrders.Select(o => LoungeMapping.ToPodOrderDto(o, pod.Name)).ToList(),
            ExtensionRequests = extensionRequests.Select(r => LoungeMapping.ToExtensionRequestDto(r, pod.Name, pod.QrSlug)).ToList(),
            MenuItems = menuItems.Select(LoungeMapping.ToMenuItemDto).ToList(),
            SessionGamingAmount = gamingAmount,
            SessionOrdersTotal = ordersTotal,
            RunningTabTotal = gamingAmount + ordersTotal,
            ServerUtcNow = utcNow
        };

        return Results.Ok(qrState);
    }

    private static async Task<IResult> CreateQrExtensionRequestAsync(
        string qrSlug,
        CreateExtensionRequestDto request,
        RespawnDbContext db,
        IHubContext<LoungeHub, ILoungeHubClient> hub,
        CancellationToken ct)
    {
        if (request.RequestedMinutes <= 0 || request.RequestedMinutes > 720)
        {
            return Results.BadRequest(new { error = "RequestedMinutes must be between 1 and 720." });
        }

        var utcNow = DateTime.UtcNow;
        var normalizedSlug = qrSlug.Trim().ToLowerInvariant();

        var pod = await db.Pods.AsNoTracking()
            .FirstOrDefaultAsync(p => p.QrSlug.ToLower() == normalizedSlug, ct);

        if (pod is null)
        {
            return Results.NotFound(new { error = $"No pod found for QR slug '{qrSlug}'." });
        }

        var activeSession = await db.GameSessions.AsNoTracking()
            .Where(s => s.PodId == pod.Id && s.Status == SessionStatus.Active)
            .OrderByDescending(s => s.StartTimeUtc)
            .FirstOrDefaultAsync(ct);

        if (activeSession is null)
        {
            return Results.Conflict(new { error = "Cannot request a session extension when no active session is running on this pod." });
        }

        var entity = new ExtensionRequest
        {
            Id = Guid.NewGuid(),
            BranchId = pod.BranchId,
            LocationId = pod.LocationId,
            PodId = pod.Id,
            GameSessionId = activeSession.Id,
            RequestedMinutes = request.RequestedMinutes,
            EstimatedAdditionalCost = LoungeMapping.CalculateProratedCost(pod.HourlyRate, request.RequestedMinutes),
            Status = ExtensionRequestStatus.Pending,
            CreatedAtUtc = utcNow
        };

        db.ExtensionRequests.Add(entity);
        await db.SaveChangesAsync(ct);

        var dto = LoungeMapping.ToExtensionRequestDto(entity, pod.Name, pod.QrSlug);
        await hub.BroadcastExtensionRequestedAsync(dto);

        return Results.Created($"{ApiRoutes.ExtensionRequests.Base}/{entity.Id:D}", dto);
    }
}
