using RespawnHub.Shared.Enums;

namespace RespawnHub.Shared.Dtos;

public sealed class MenuItemDto
{
    public Guid Id { get; set; }
    public string BranchId { get; set; } = "main";
    public string LocationId { get; set; } = "floor-1";
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public bool IsAvailable { get; set; } = true;
    public string Description { get; set; } = string.Empty;
}

public sealed class CreateOrderRequest
{
    public Guid? PodId { get; set; }
    public string? QrSlug { get; set; }
    public Guid MenuItemId { get; set; }
    public int Quantity { get; set; } = 1;
    public string? Notes { get; set; }
}

public sealed class UpdateOrderStatusRequest
{
    public OrderStatus Status { get; set; }
}

public sealed class PodOrderDto
{
    public Guid Id { get; set; }
    public string BranchId { get; set; } = "main";
    public string LocationId { get; set; } = "floor-1";
    public Guid PodId { get; set; }
    public string PodName { get; set; } = string.Empty;
    public Guid GameSessionId { get; set; }
    public Guid MenuItemId { get; set; }
    public string ItemName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TotalPrice { get; set; }
    public string? Notes { get; set; }
    public OrderStatus Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
