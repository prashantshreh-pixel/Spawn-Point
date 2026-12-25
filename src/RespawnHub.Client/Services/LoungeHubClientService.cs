using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;
using RespawnHub.Shared.Constants;
using RespawnHub.Shared.Dtos;

namespace RespawnHub.Client.Services;

public sealed class LoungeHubClientService : IAsyncDisposable
{
    private readonly NavigationManager _navigation;
    private readonly SemaphoreSlim _startLock = new(1, 1);
    private readonly HashSet<string> _joinedBranches = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<Guid> _joinedPods = new();

    private HubConnection? _connection;

    public LoungeHubClientService(NavigationManager navigation)
    {
        _navigation = navigation;
    }

    public HubConnectionState ConnectionState => _connection?.State ?? HubConnectionState.Disconnected;
    public bool IsConnected => ConnectionState == HubConnectionState.Connected;

    public event Action<HubConnectionState>? ConnectionStateChanged;
    public event Action<PodStatusChangedDto>? PodStatusChanged;
    public event Action<CountdownSyncDto>? CountdownSync;
    public event Action<FiveMinuteWarningDto>? FiveMinuteWarning;
    public event Action<PodOrderDto>? OrderReceived;
    public event Action<PodOrderDto>? OrderStatusChanged;
    public event Action<ExtensionRequestDto>? ExtensionRequested;
    public event Action<ExtensionRequestDto>? ExtensionResolved;

    public async Task EnsureConnectedAsync(CancellationToken ct = default)
    {
        await _startLock.WaitAsync(ct);
        try
        {
            if (_connection is null)
            {
                var hubUri = _navigation.ToAbsoluteUri(LoungeHubConstants.HubUrl);

                _connection = new HubConnectionBuilder()
                    .WithUrl(hubUri)
                    .WithAutomaticReconnect(new[]
                    {
                        TimeSpan.Zero,
                        TimeSpan.FromSeconds(2),
                        TimeSpan.FromSeconds(5),
                        TimeSpan.FromSeconds(10)
                    })
                    .Build();

                RegisterHandlers(_connection);

                _connection.Reconnecting += _ =>
                {
                    ConnectionStateChanged?.Invoke(HubConnectionState.Reconnecting);
                    return Task.CompletedTask;
                };

                _connection.Reconnected += async _ =>
                {
                    ConnectionStateChanged?.Invoke(HubConnectionState.Connected);
                    await RejoinTrackedGroupsAsync();
                };

                _connection.Closed += _ =>
                {
                    ConnectionStateChanged?.Invoke(HubConnectionState.Disconnected);
                    return Task.CompletedTask;
                };
            }

            if (_connection.State == HubConnectionState.Disconnected)
            {
                await _connection.StartAsync(ct);
                ConnectionStateChanged?.Invoke(_connection.State);
                await RejoinTrackedGroupsAsync();
            }
        }
        finally
        {
            _startLock.Release();
        }
    }

    public async Task JoinBranchGroupAsync(string? branchId)
    {
        await EnsureConnectedAsync();
        var normalized = NormalizeBranchKey(branchId);
        _joinedBranches.Add(normalized);

        if (_connection?.State == HubConnectionState.Connected)
        {
            await _connection.InvokeAsync(LoungeHubConstants.JoinBranchGroup, branchId);
        }
    }

    public async Task LeaveBranchGroupAsync(string? branchId)
    {
        var normalized = NormalizeBranchKey(branchId);
        _joinedBranches.Remove(normalized);

        if (_connection?.State == HubConnectionState.Connected)
        {
            await _connection.InvokeAsync(LoungeHubConstants.LeaveBranchGroup, branchId);
        }
    }

    public async Task JoinPodGroupAsync(Guid podId)
    {
        await EnsureConnectedAsync();
        _joinedPods.Add(podId);

        if (_connection?.State == HubConnectionState.Connected)
        {
            await _connection.InvokeAsync(LoungeHubConstants.JoinPodGroup, podId);
        }
    }

    public async Task LeavePodGroupAsync(Guid podId)
    {
        _joinedPods.Remove(podId);

        if (_connection?.State == HubConnectionState.Connected)
        {
            await _connection.InvokeAsync(LoungeHubConstants.LeavePodGroup, podId);
        }
    }

    private void RegisterHandlers(HubConnection connection)
    {
        connection.On<PodStatusChangedDto>(
            LoungeHubConstants.PodStatusChanged,
            payload => PodStatusChanged?.Invoke(payload));

        connection.On<CountdownSyncDto>(
            LoungeHubConstants.CountdownSync,
            payload => CountdownSync?.Invoke(payload));

        connection.On<FiveMinuteWarningDto>(
            LoungeHubConstants.FiveMinuteWarning,
            payload => FiveMinuteWarning?.Invoke(payload));

        connection.On<PodOrderDto>(
            LoungeHubConstants.OrderReceived,
            payload => OrderReceived?.Invoke(payload));

        connection.On<PodOrderDto>(
            LoungeHubConstants.OrderStatusChanged,
            payload => OrderStatusChanged?.Invoke(payload));

        connection.On<ExtensionRequestDto>(
            LoungeHubConstants.ExtensionRequested,
            payload => ExtensionRequested?.Invoke(payload));

        connection.On<ExtensionRequestDto>(
            LoungeHubConstants.ExtensionResolved,
            payload => ExtensionResolved?.Invoke(payload));
    }

    private async Task RejoinTrackedGroupsAsync()
    {
        if (_connection?.State != HubConnectionState.Connected)
        {
            return;
        }

        foreach (var branch in _joinedBranches.ToList())
        {
            var arg = branch == "all" ? null : branch;
            await _connection.InvokeAsync(LoungeHubConstants.JoinBranchGroup, arg);
        }

        foreach (var podId in _joinedPods.ToList())
        {
            await _connection.InvokeAsync(LoungeHubConstants.JoinPodGroup, podId);
        }
    }

    private static string NormalizeBranchKey(string? branchId)
    {
        return string.IsNullOrWhiteSpace(branchId) || branchId.Trim().Equals("all", StringComparison.OrdinalIgnoreCase)
            ? "all"
            : branchId.Trim().ToLowerInvariant();
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }

        _startLock.Dispose();
    }
}
