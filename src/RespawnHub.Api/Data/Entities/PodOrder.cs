using RespawnHub.Shared.Enums;

namespace RespawnHub.Api.Data.Entities;

public class PodOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string BranchId { get; set; } = "main";
    public string LocationId { get; set; } = "floor-1";
    public Guid PodId { get; set; }
    public Guid GameSessionId { get; set; }
    public Guid MenuItemId { get; set; }
    public string ItemName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TotalPrice { get; set; }
    public string? Notes { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public Pod? Pod { get; set; }
    public GameSession? GameSession { get; set; }
    public MenuItem? MenuItem { get; set; }
}
