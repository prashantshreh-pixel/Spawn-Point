using System.Text.Json;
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

public static class SessionEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapSessionEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(ApiRoutes.Sessions.Start, StartSessionAsync);
        app.MapPost(ApiRoutes.Sessions.ExtendTemplate, ExtendSessionAsync);
        app.MapPost(ApiRoutes.Sessions.EndTemplate, EndSessionAsync);

        return app;
    }

    private static async Task<IResult> StartSessionAsync(
        StartSessionRequest request,
        RespawnDbContext db,
        IHubContext<LoungeHub, ILoungeHubClient> hub,
        CancellationToken ct)
    {
        if (request.DurationMinutes <= 0 || request.DurationMinutes > 1440)
        {
            return Results.BadRequest(new { error = "DurationMinutes must be between 1 and 1440." });
        }

        var pod = await db.Pods.FirstOrDefaultAsync(p => p.Id == request.PodId, ct);
        if (pod is null)
        {
            return Results.NotFound(new { error = $"Pod '{request.PodId}' was not found." });
        }

        if (pod.Status == PodStatus.Maintenance)
        {
            return Results.Conflict(new { error = $"Pod '{pod.Name}' is currently in Maintenance mode." });
        }

        var existingActive = await db.GameSessions.AnyAsync(
            s => s.PodId == pod.Id && s.Status == SessionStatus.Active,
            ct);

        if (existingActive)
        {
            return Results.Conflict(new { error = $"Pod '{pod.Name}' already has an active gaming session." });
        }

        var utcNow = DateTime.UtcNow;
        var session = new GameSession
        {
            Id = Guid.NewGuid(),
            BranchId = pod.BranchId,
            LocationId = pod.LocationId,
            PodId = pod.Id,
            StartTimeUtc = utcNow,
            ScheduledEndTimeUtc = utcNow.AddMinutes(request.DurationMinutes),
            Status = SessionStatus.Active,
            TotalAmount = LoungeMapping.CalculateProratedCost(pod.HourlyRate, request.DurationMinutes),
            FiveMinuteWarningSent = false
        };

        pod.Status = PodStatus.Active;
        db.GameSessions.Add(session);
        await db.SaveChangesAsync(ct);

        var podDto = LoungeMapping.ToPodDto(pod, session, Array.Empty<PodOrder>(), utcNow);
        await hub.BroadcastPodStatusChangedAsync(LoungeMapping.ToPodStatusChangedDto(podDto, utcNow));
        await hub.BroadcastCountdownSyncAsync(LoungeMapping.ToCountdownSyncDto(pod, session, utcNow));

        return Results.Created($"{ApiRoutes.Sessions.Base}/{session.Id:D}", podDto.ActiveSession!);
    }

    private static async Task<IResult> ExtendSessionAsync(
        Guid sessionId,
        ExtendSessionRequest request,
        RespawnDbContext db,
        IHubContext<LoungeHub, ILoungeHubClient> hub,
        CancellationToken ct)
    {
        if (request.AdditionalMinutes <= 0 || request.AdditionalMinutes > 720)
        {
            return Results.BadRequest(new { error = "AdditionalMinutes must be between 1 and 720." });
        }

        var session = await db.GameSessions
            .Include(s => s.Pod)
            .Include(s => s.Orders)
            .FirstOrDefaultAsync(s => s.Id == sessionId, ct);

        if (session is null || session.Pod is null)
        {
            return Results.NotFound(new { error = $"Session '{sessionId}' was not found." });
        }

        if (session.Status != SessionStatus.Active)
        {
            return Results.Conflict(new { error = "Only active sessions can be extended." });
        }

        var utcNow = DateTime.UtcNow;
        var currentEndUtc = LoungeMapping.EnsureUtc(session.ScheduledEndTimeUtc);
        var extensionBase = currentEndUtc > utcNow ? currentEndUtc : utcNow;

        session.ScheduledEndTimeUtc = DateTime.SpecifyKind(
            extensionBase.AddMinutes(request.AdditionalMinutes),
            DateTimeKind.Utc);
        session.TotalAmount += LoungeMapping.CalculateProratedCost(session.Pod.HourlyRate, request.AdditionalMinutes);

        if (session.ScheduledEndTimeUtc - utcNow > TimeSpan.FromMinutes(5))
        {
            session.FiveMinuteWarningSent = false;
            if (session.Pod.Status == PodStatus.EndingSoon || session.Pod.Status == PodStatus.Available)
            {
                session.Pod.Status = PodStatus.Active;
            }
        }

        await db.SaveChangesAsync(ct);

        var podDto = LoungeMapping.ToPodDto(session.Pod, session, session.Orders, utcNow);
        await hub.BroadcastPodStatusChangedAsync(LoungeMapping.ToPodStatusChangedDto(podDto, utcNow));
        await hub.BroadcastCountdownSyncAsync(LoungeMapping.ToCountdownSyncDto(session.Pod, session, utcNow));

        return Results.Ok(podDto.ActiveSession!);
    }

    private static async Task<IResult> EndSessionAsync(
        Guid sessionId,
        HttpRequest httpRequest,
        RespawnDbContext db,
        IHubContext<LoungeHub, ILoungeHubClient> hub,
        CancellationToken ct)
    {
        var cancel = false;
        if (httpRequest.ContentLength is null or > 0)
        {
            using var reader = new StreamReader(httpRequest.Body);
            var rawBody = await reader.ReadToEndAsync(ct);
            if (!string.IsNullOrWhiteSpace(rawBody))
            {
                try
                {
                    var body = JsonSerializer.Deserialize<EndSessionRequest>(rawBody, JsonOptions);
                    if (body is not null)
                    {
                        cancel = body.Cancel;
                    }
                }
                catch (JsonException)
                {
                    return Results.BadRequest(new { error = "Invalid JSON payload for EndSessionRequest." });
                }
            }
        }

        var session = await db.GameSessions
            .Include(s => s.Pod)
            .Include(s => s.Orders)
            .FirstOrDefaultAsync(s => s.Id == sessionId, ct);

        if (session is null || session.Pod is null)
        {
            return Results.NotFound(new { error = $"Session '{sessionId}' was not found." });
        }

        var utcNow = DateTime.UtcNow;

        if (session.Status == SessionStatus.Active)
        {
            session.Status = cancel ? SessionStatus.Cancelled : SessionStatus.Completed;
            session.ActualEndTimeUtc = utcNow;

            if (session.Pod.Status != PodStatus.Maintenance)
            {
                session.Pod.Status = PodStatus.Available;
            }

            var pendingRequests = await db.ExtensionRequests
                .Where(r => r.GameSessionId == session.Id && r.Status == ExtensionRequestStatus.Pending)
                .ToListAsync(ct);

            foreach (var ext in pendingRequests)
            {
                ext.Status = ExtensionRequestStatus.Declined;
                ext.ResolvedAtUtc = utcNow;
            }

            await db.SaveChangesAsync(ct);

            foreach (var ext in pendingRequests)
            {
                var extDto = LoungeMapping.ToExtensionRequestDto(ext, session.Pod.Name, session.Pod.QrSlug);
                await hub.BroadcastExtensionResolvedAsync(extDto);
            }

            var podDto = LoungeMapping.ToPodDto(session.Pod, null, null, utcNow);
            await hub.BroadcastPodStatusChangedAsync(LoungeMapping.ToPodStatusChangedDto(podDto, utcNow));
        }

        var resultDto = LoungeMapping.ToActiveSessionDto(
            session,
            session.Pod.Name,
            session.Pod.HourlyRate,
            session.Orders,
            utcNow);

        return Results.Ok(resultDto);
    }
}
