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

public static class MenuAndOrderEndpoints
{
    public static IEndpointRouteBuilder MapMenuAndOrderEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(ApiRoutes.Menu.Base, GetMenuAsync);
        app.MapGet(ApiRoutes.Orders.Base, GetOrdersAsync);
        app.MapPost(ApiRoutes.Orders.Base, CreateOrderAsync);
        app.MapPatch(ApiRoutes.Orders.UpdateStatusTemplate, UpdateOrderStatusAsync);

        return app;
    }

    private static async Task<IResult> GetMenuAsync(
        string? branchId,
        RespawnDbContext db,
        CancellationToken ct)
    {
        var branchFilter = LoungeMapping.NormalizeBranchFilter(branchId);

        var query = db.MenuItems.AsNoTracking();
        if (branchFilter is not null)
        {
            query = query.Where(m => m.BranchId.ToLower() == branchFilter);
        }

        var items = await query
            .OrderBy(m => m.Category)
            .ThenBy(m => m.Name)
            .ToListAsync(ct);

        return Results.Ok(items.Select(LoungeMapping.ToMenuItemDto).ToList());
    }

    private static async Task<IResult> GetOrdersAsync(
        string? branchId,
        RespawnDbContext db,
        CancellationToken ct)
    {
        var branchFilter = LoungeMapping.NormalizeBranchFilter(branchId);

        var query = db.PodOrders.AsNoTracking()
            .Include(o => o.Pod)
            .AsQueryable();

        if (branchFilter is not null)
        {
            query = query.Where(o => o.BranchId.ToLower() == branchFilter);
        }

        var orders = await query
            .OrderByDescending(o => o.CreatedAtUtc)
            .ToListAsync(ct);

        var result = orders
            .Select(o => LoungeMapping.ToPodOrderDto(o, o.Pod?.Name ?? "Unknown Pod"))
            .ToList();

        return Results.Ok(result);
    }

    private static async Task<IResult> CreateOrderAsync(
        CreateOrderRequest request,
        RespawnDbContext db,
        IHubContext<LoungeHub, ILoungeHubClient> hub,
        CancellationToken ct)
    {
        if (request.Quantity <= 0 || request.Quantity > 50)
        {
            return Results.BadRequest(new { error = "Quantity must be between 1 and 50." });
        }

        if (!request.PodId.HasValue && string.IsNullOrWhiteSpace(request.QrSlug))
        {
            return Results.BadRequest(new { error = "Either PodId or QrSlug must be provided." });
        }

        Pod? pod = null;
        if (request.PodId.HasValue)
        {
            pod = await db.Pods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.PodId.Value, ct);
        }
        else if (!string.IsNullOrWhiteSpace(request.QrSlug))
        {
            var normalizedSlug = request.QrSlug.Trim().ToLowerInvariant();
            pod = await db.Pods.AsNoTracking().FirstOrDefaultAsync(p => p.QrSlug.ToLower() == normalizedSlug, ct);
        }

        if (pod is null)
        {
            return Results.NotFound(new { error = "Pod was not found." });
        }

        var activeSession = await db.GameSessions
            .Include(s => s.Orders)
            .Where(s => s.PodId == pod.Id && s.Status == SessionStatus.Active)
            .OrderByDescending(s => s.StartTimeUtc)
            .FirstOrDefaultAsync(ct);

        if (activeSession is null)
        {
            return Results.Conflict(new { error = "An active gaming session is required to place an order on this pod." });
        }

        var menuItem = await db.MenuItems.AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == request.MenuItemId, ct);

        if (menuItem is null)
        {
            return Results.NotFound(new { error = $"Menu item '{request.MenuItemId}' was not found." });
        }

        if (!menuItem.IsAvailable)
        {
            return Results.BadRequest(new { error = $"Menu item '{menuItem.Name}' is currently unavailable." });
        }

        var utcNow = DateTime.UtcNow;
        var unitPrice = Math.Round(menuItem.Price, 2, MidpointRounding.AwayFromZero);
        var totalPrice = Math.Round(unitPrice * request.Quantity, 2, MidpointRounding.AwayFromZero);

        var order = new PodOrder
        {
            Id = Guid.NewGuid(),
            BranchId = pod.BranchId,
            LocationId = pod.LocationId,
            PodId = pod.Id,
            GameSessionId = activeSession.Id,
            MenuItemId = menuItem.Id,
            ItemName = menuItem.Name,
            Quantity = request.Quantity,
            UnitPrice = unitPrice,
            TotalPrice = totalPrice,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            Status = OrderStatus.Pending,
            CreatedAtUtc = utcNow
        };

        db.PodOrders.Add(order);
        await db.SaveChangesAsync(ct);

        var orderDto = LoungeMapping.ToPodOrderDto(order, pod.Name);
        await hub.BroadcastOrderReceivedAsync(orderDto);

        var allSessionOrders = activeSession.Orders
            .UnionBy(new[] { order }, o => o.Id)
            .ToList();
        var podDto = LoungeMapping.ToPodDto(pod, activeSession, allSessionOrders, utcNow);
        await hub.BroadcastPodStatusChangedAsync(LoungeMapping.ToPodStatusChangedDto(podDto, utcNow));

        return Results.Created($"{ApiRoutes.Orders.Base}/{order.Id:D}", orderDto);
    }

    private static async Task<IResult> UpdateOrderStatusAsync(
        Guid orderId,
        UpdateOrderStatusRequest request,
        RespawnDbContext db,
        IHubContext<LoungeHub, ILoungeHubClient> hub,
        CancellationToken ct)
    {
        var order = await db.PodOrders
            .Include(o => o.Pod)
            .Include(o => o.GameSession)
                .ThenInclude(s => s!.Orders)
            .FirstOrDefaultAsync(o => o.Id == orderId, ct);

        if (order is null || order.Pod is null)
        {
            return Results.NotFound(new { error = $"Order '{orderId}' was not found." });
        }

        var previousStatus = order.Status;
        order.Status = request.Status;
        await db.SaveChangesAsync(ct);

        var utcNow = DateTime.UtcNow;
        var orderDto = LoungeMapping.ToPodOrderDto(order, order.Pod.Name);
        await hub.BroadcastOrderStatusChangedAsync(orderDto);

        if ((previousStatus == OrderStatus.Cancelled) != (order.Status == OrderStatus.Cancelled)
            && order.GameSession is not null
            && order.GameSession.Status == SessionStatus.Active)
        {
            var podDto = LoungeMapping.ToPodDto(order.Pod, order.GameSession, order.GameSession.Orders, utcNow);
            await hub.BroadcastPodStatusChangedAsync(LoungeMapping.ToPodStatusChangedDto(podDto, utcNow));
        }

        return Results.Ok(orderDto);
    }
}
