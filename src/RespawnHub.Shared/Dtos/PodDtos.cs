using RespawnHub.Shared.Enums;

namespace RespawnHub.Shared.Dtos;

public sealed class PodDto
{
    public Guid Id { get; set; }
    public string BranchId { get; set; } = "main";
    public string LocationId { get; set; } = "floor-1";
    public string Name { get; set; } = string.Empty;
    public ConsoleType ConsoleType { get; set; }
    public decimal HourlyRate { get; set; }
    public string MqttTopic { get; set; } = string.Empty;
    public string QrSlug { get; set; } = string.Empty;
    public PodStatus Status { get; set; }
    public ActiveSessionDto? ActiveSession { get; set; }
    public decimal CurrentTabTotal { get; set; }
}

public sealed class CreatePodRequest
{
    public string BranchId { get; set; } = "main";
    public string LocationId { get; set; } = "floor-1";
    public string Name { get; set; } = string.Empty;
    public ConsoleType ConsoleType { get; set; } = ConsoleType.PS5;
    public decimal HourlyRate { get; set; } = 10.00m;
    public string? QrSlug { get; set; }
    public string? MqttTopic { get; set; }
    public PodStatus Status { get; set; } = PodStatus.Available;
}

public sealed class UpdatePodRequest
{
    public string BranchId { get; set; } = "main";
    public string LocationId { get; set; } = "floor-1";
    public string Name { get; set; } = string.Empty;
    public ConsoleType ConsoleType { get; set; } = ConsoleType.PS5;
    public decimal HourlyRate { get; set; } = 10.00m;
    public string? QrSlug { get; set; }
    public string? MqttTopic { get; set; }
    public PodStatus Status { get; set; } = PodStatus.Available;
}

public sealed class PodQrStateDto
{
    public PodDto Pod { get; set; } = new();
    public ActiveSessionDto? ActiveSession { get; set; }
    public List<PodOrderDto> SessionOrders { get; set; } = new();
    public List<ExtensionRequestDto> ExtensionRequests { get; set; } = new();
    public List<MenuItemDto> MenuItems { get; set; } = new();
    public decimal SessionGamingAmount { get; set; }
    public decimal SessionOrdersTotal { get; set; }
    public decimal RunningTabTotal { get; set; }
    public DateTime ServerUtcNow { get; set; }
}
