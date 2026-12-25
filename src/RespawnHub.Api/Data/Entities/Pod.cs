using RespawnHub.Shared.Enums;

namespace RespawnHub.Api.Data.Entities;

public class Pod
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string BranchId { get; set; } = "main";
    public string LocationId { get; set; } = "floor-1";
    public string Name { get; set; } = string.Empty;
    public ConsoleType ConsoleType { get; set; } = ConsoleType.PS5;
    public decimal HourlyRate { get; set; }
    public string MqttTopic { get; set; } = string.Empty;
    public string QrSlug { get; set; } = string.Empty;
    public PodStatus Status { get; set; } = PodStatus.Available;

    public ICollection<GameSession> Sessions { get; set; } = new List<GameSession>();
    public ICollection<PodOrder> Orders { get; set; } = new List<PodOrder>();
    public ICollection<ExtensionRequest> ExtensionRequests { get; set; } = new List<ExtensionRequest>();
}
