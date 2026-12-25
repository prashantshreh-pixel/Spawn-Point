using Microsoft.AspNetCore.SignalR;
using RespawnHub.Shared.Constants;
using RespawnHub.Shared.Dtos;

namespace RespawnHub.Api.Hubs;

public static class LoungeHubBroadcastExtensions
{
    private static IReadOnlyList<string> TargetGroups(string branchId, Guid podId) =>
        new[]
        {
            LoungeHubConstants.BranchGroup(branchId),
            LoungeHubConstants.AllBranchesGroup,
            LoungeHubConstants.PodGroup(podId)
        }
        .Distinct(StringComparer.Ordinal)
        .ToArray();

    public static Task BroadcastPodStatusChangedAsync(
        this IHubContext<LoungeHub, ILoungeHubClient> hub,
        PodStatusChangedDto dto) =>
        hub.Clients.Groups(TargetGroups(dto.BranchId, dto.PodId)).PodStatusChanged(dto);

    public static Task BroadcastCountdownSyncAsync(
        this IHubContext<LoungeHub, ILoungeHubClient> hub,
        CountdownSyncDto dto) =>
        hub.Clients.Groups(TargetGroups(dto.BranchId, dto.PodId)).CountdownSync(dto);

    public static Task BroadcastFiveMinuteWarningAsync(
        this IHubContext<LoungeHub, ILoungeHubClient> hub,
        FiveMinuteWarningDto dto) =>
        hub.Clients.Groups(TargetGroups(dto.BranchId, dto.PodId)).FiveMinuteWarning(dto);

    public static Task BroadcastOrderReceivedAsync(
        this IHubContext<LoungeHub, ILoungeHubClient> hub,
        PodOrderDto dto) =>
        hub.Clients.Groups(TargetGroups(dto.BranchId, dto.PodId)).OrderReceived(dto);

    public static Task BroadcastOrderStatusChangedAsync(
        this IHubContext<LoungeHub, ILoungeHubClient> hub,
        PodOrderDto dto) =>
        hub.Clients.Groups(TargetGroups(dto.BranchId, dto.PodId)).OrderStatusChanged(dto);

    public static Task BroadcastExtensionRequestedAsync(
        this IHubContext<LoungeHub, ILoungeHubClient> hub,
        ExtensionRequestDto dto) =>
        hub.Clients.Groups(TargetGroups(dto.BranchId, dto.PodId)).ExtensionRequested(dto);

    public static Task BroadcastExtensionResolvedAsync(
        this IHubContext<LoungeHub, ILoungeHubClient> hub,
        ExtensionRequestDto dto) =>
        hub.Clients.Groups(TargetGroups(dto.BranchId, dto.PodId)).ExtensionResolved(dto);
}
