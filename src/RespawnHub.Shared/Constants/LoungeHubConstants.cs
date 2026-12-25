namespace RespawnHub.Shared.Constants;

public static class LoungeHubConstants
{
    public const string HubUrl = "/hubs/lounge";

    // Client event method names (Server -> Client)
    public const string PodStatusChanged = "PodStatusChanged";
    public const string CountdownSync = "CountdownSync";
    public const string FiveMinuteWarning = "FiveMinuteWarning";
    public const string OrderReceived = "OrderReceived";
    public const string OrderStatusChanged = "OrderStatusChanged";
    public const string ExtensionRequested = "ExtensionRequested";
    public const string ExtensionResolved = "ExtensionResolved";

    // Server hub method names (Client -> Server)
    public const string JoinBranchGroup = "JoinBranchGroup";
    public const string LeaveBranchGroup = "LeaveBranchGroup";
    public const string JoinPodGroup = "JoinPodGroup";
    public const string LeavePodGroup = "LeavePodGroup";

    // Group naming helpers (shared by SignalR Hub, REST endpoints, and IoT background worker)
    public const string AllBranchesGroup = "branch:all";

    public static string BranchGroup(string? branchId)
    {
        if (string.IsNullOrWhiteSpace(branchId) || branchId.Trim().Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            return AllBranchesGroup;
        }

        return $"branch:{branchId.Trim().ToLowerInvariant()}";
    }

    public static string PodGroup(Guid podId) => $"pod:{podId:D}";
}
