using RespawnHub.Shared.Enums;

namespace RespawnHub.Api.Data.Entities;

public class ExtensionRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string BranchId { get; set; } = "main";
    public string LocationId { get; set; } = "floor-1";
    public Guid PodId { get; set; }
    public Guid GameSessionId { get; set; }
    public int RequestedMinutes { get; set; }
    public decimal EstimatedAdditionalCost { get; set; }
    public ExtensionRequestStatus Status { get; set; } = ExtensionRequestStatus.Pending;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAtUtc { get; set; }

    public Pod? Pod { get; set; }
    public GameSession? GameSession { get; set; }
}
