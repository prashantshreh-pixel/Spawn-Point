using RespawnHub.Shared.Enums;

namespace RespawnHub.Shared.Dtos;

public sealed class ActiveSessionDto
{
    public Guid Id { get; set; }
    public string BranchId { get; set; } = "main";
    public string LocationId { get; set; } = "floor-1";
    public Guid PodId { get; set; }
    public string PodName { get; set; } = string.Empty;
    public DateTime StartTimeUtc { get; set; }
    public DateTime ScheduledEndTimeUtc { get; set; }
    public DateTime? ActualEndTimeUtc { get; set; }
    public SessionStatus Status { get; set; }
    public decimal HourlyRate { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal OrdersTotal { get; set; }
    public decimal TabTotal { get; set; }
    public bool FiveMinuteWarningSent { get; set; }
    public DateTime ServerUtcNow { get; set; }
}

public sealed class StartSessionRequest
{
    public Guid PodId { get; set; }
    public int DurationMinutes { get; set; } = 60;
}

public sealed class ExtendSessionRequest
{
    public int AdditionalMinutes { get; set; } = 30;
}

public sealed class EndSessionRequest
{
    public bool Cancel { get; set; } = false;
}

public sealed class CreateExtensionRequestDto
{
    public int RequestedMinutes { get; set; } = 30;
}

public sealed class ExtensionRequestDto
{
    public Guid Id { get; set; }
    public string BranchId { get; set; } = "main";
    public string LocationId { get; set; } = "floor-1";
    public Guid PodId { get; set; }
    public string PodName { get; set; } = string.Empty;
    public string QrSlug { get; set; } = string.Empty;
    public Guid GameSessionId { get; set; }
    public int RequestedMinutes { get; set; }
    public decimal EstimatedAdditionalCost { get; set; }
    public ExtensionRequestStatus Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? ResolvedAtUtc { get; set; }
}
