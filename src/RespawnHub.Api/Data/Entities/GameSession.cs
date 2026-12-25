using RespawnHub.Shared.Enums;

namespace RespawnHub.Api.Data.Entities;

public class GameSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string BranchId { get; set; } = "main";
    public string LocationId { get; set; } = "floor-1";
    public Guid PodId { get; set; }
    public DateTime StartTimeUtc { get; set; }
    public DateTime ScheduledEndTimeUtc { get; set; }
    public DateTime? ActualEndTimeUtc { get; set; }
    public SessionStatus Status { get; set; } = SessionStatus.Active;
    public decimal TotalAmount { get; set; }
    public bool FiveMinuteWarningSent { get; set; }

    public Pod? Pod { get; set; }
    public ICollection<PodOrder> Orders { get; set; } = new List<PodOrder>();
    public ICollection<ExtensionRequest> ExtensionRequests { get; set; } = new List<ExtensionRequest>();
}
