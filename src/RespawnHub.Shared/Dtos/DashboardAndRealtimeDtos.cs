using RespawnHub.Shared.Enums;

namespace RespawnHub.Shared.Dtos;

public sealed class AdminDashboardDto
{
    public string? SelectedBranchId { get; set; }
    public List<string> AvailableBranches { get; set; } = new();
    public List<PodDto> Pods { get; set; } = new();
    public List<PodOrderDto> ActiveOrders { get; set; } = new();
    public List<ExtensionRequestDto> PendingExtensionRequests { get; set; } = new();
    public DateTime ServerUtcNow { get; set; }
}

public sealed class PodStatusChangedDto
{
    public Guid PodId { get; set; }
    public string BranchId { get; set; } = "main";
    public string LocationId { get; set; } = "floor-1";
    public string PodName { get; set; } = string.Empty;
    public string QrSlug { get; set; } = string.Empty;
    public PodStatus Status { get; set; }
    public ActiveSessionDto? ActiveSession { get; set; }
    public decimal CurrentTabTotal { get; set; }
    public DateTime ServerUtcNow { get; set; }
}

public sealed class CountdownSyncDto
{
    public Guid PodId { get; set; }
    public Guid GameSessionId { get; set; }
    public string BranchId { get; set; } = "main";
    public PodStatus PodStatus { get; set; }
    public DateTime StartTimeUtc { get; set; }
    public DateTime ScheduledEndTimeUtc { get; set; }
    public int RemainingSeconds { get; set; }
    public bool FiveMinuteWarningSent { get; set; }
    public DateTime ServerUtcNow { get; set; }
}

public sealed class FiveMinuteWarningDto
{
    public Guid PodId { get; set; }
    public Guid GameSessionId { get; set; }
    public string BranchId { get; set; } = "main";
    public string PodName { get; set; } = string.Empty;
    public string QrSlug { get; set; } = string.Empty;
    public DateTime ScheduledEndTimeUtc { get; set; }
    public int RemainingSeconds { get; set; }
    public string Message { get; set; } = string.Empty;
    public DateTime ServerUtcNow { get; set; }
}
