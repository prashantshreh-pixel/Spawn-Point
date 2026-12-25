using Microsoft.AspNetCore.SignalR;
using RespawnHub.Shared.Constants;

namespace RespawnHub.Api.Hubs;

public class LoungeHub : Hub<ILoungeHubClient>
{
    private readonly ILogger<LoungeHub> _logger;

    public LoungeHub(ILogger<LoungeHub> logger)
    {
        _logger = logger;
    }

    public async Task JoinBranchGroup(string? branchId)
    {
        var group = LoungeHubConstants.BranchGroup(branchId);
        await Groups.AddToGroupAsync(Context.ConnectionId, group);
        _logger.LogDebug("Connection {ConnectionId} joined group {Group}", Context.ConnectionId, group);
    }

    public async Task LeaveBranchGroup(string? branchId)
    {
        var group = LoungeHubConstants.BranchGroup(branchId);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, group);
        _logger.LogDebug("Connection {ConnectionId} left group {Group}", Context.ConnectionId, group);
    }

    public async Task JoinPodGroup(Guid podId)
    {
        var group = LoungeHubConstants.PodGroup(podId);
        await Groups.AddToGroupAsync(Context.ConnectionId, group);
        _logger.LogDebug("Connection {ConnectionId} joined group {Group}", Context.ConnectionId, group);
    }

    public async Task LeavePodGroup(Guid podId)
    {
        var group = LoungeHubConstants.PodGroup(podId);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, group);
        _logger.LogDebug("Connection {ConnectionId} left group {Group}", Context.ConnectionId, group);
    }
}
