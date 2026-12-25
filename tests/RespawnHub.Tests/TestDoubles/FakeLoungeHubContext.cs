using Microsoft.AspNetCore.SignalR;
using RespawnHub.Api.Hubs;
using RespawnHub.Shared.Dtos;

namespace RespawnHub.Tests.TestDoubles;

public sealed record BroadcastRecord<TPayload>(IReadOnlyList<string> TargetGroups, TPayload Payload);

public sealed class FakeLoungeHubContext : IHubContext<LoungeHub, ILoungeHubClient>
{
    private readonly FakeHubClients _clients;

    public FakeLoungeHubContext()
    {
        _clients = new FakeHubClients(this);
    }

    public List<BroadcastRecord<PodStatusChangedDto>> PodStatusChanges { get; } = new();
    public List<BroadcastRecord<CountdownSyncDto>> CountdownSyncs { get; } = new();
    public List<BroadcastRecord<FiveMinuteWarningDto>> FiveMinuteWarnings { get; } = new();
    public List<BroadcastRecord<PodOrderDto>> OrdersReceived { get; } = new();
    public List<BroadcastRecord<PodOrderDto>> OrderStatusChanges { get; } = new();
    public List<BroadcastRecord<ExtensionRequestDto>> ExtensionsRequested { get; } = new();
    public List<BroadcastRecord<ExtensionRequestDto>> ExtensionsResolved { get; } = new();

    public IHubClients<ILoungeHubClient> Clients => _clients;
    public IGroupManager Groups => throw new NotSupportedException("Group management is not used in unit tests.");

    private sealed class FakeHubClients : IHubClients<ILoungeHubClient>
    {
        private readonly FakeLoungeHubContext _owner;

        public FakeHubClients(FakeLoungeHubContext owner) => _owner = owner;

        public ILoungeHubClient All => new RecordingClient(_owner, new[] { "ALL" });
        public ILoungeHubClient AllExcept(IReadOnlyList<string> excludedConnectionIds) => All;
        public ILoungeHubClient Client(string connectionId) => new RecordingClient(_owner, new[] { $"client:{connectionId}" });
        public ILoungeHubClient Clients(IReadOnlyList<string> connectionIds) => new RecordingClient(_owner, connectionIds);
        public ILoungeHubClient Group(string groupName) => new RecordingClient(_owner, new[] { groupName });
        public ILoungeHubClient GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => Group(groupName);
        public ILoungeHubClient Groups(IReadOnlyList<string> groupNames) => new RecordingClient(_owner, groupNames.ToArray());
        public ILoungeHubClient User(string userId) => new RecordingClient(_owner, new[] { $"user:{userId}" });
        public ILoungeHubClient Users(IReadOnlyList<string> userIds) => new RecordingClient(_owner, userIds);
    }

    private sealed class RecordingClient : ILoungeHubClient
    {
        private readonly FakeLoungeHubContext _owner;
        private readonly IReadOnlyList<string> _groups;

        public RecordingClient(FakeLoungeHubContext owner, IReadOnlyList<string> groups)
        {
            _owner = owner;
            _groups = groups;
        }

        public Task PodStatusChanged(PodStatusChangedDto notification)
        {
            _owner.PodStatusChanges.Add(new BroadcastRecord<PodStatusChangedDto>(_groups, notification));
            return Task.CompletedTask;
        }

        public Task CountdownSync(CountdownSyncDto notification)
        {
            _owner.CountdownSyncs.Add(new BroadcastRecord<CountdownSyncDto>(_groups, notification));
            return Task.CompletedTask;
        }

        public Task FiveMinuteWarning(FiveMinuteWarningDto notification)
        {
            _owner.FiveMinuteWarnings.Add(new BroadcastRecord<FiveMinuteWarningDto>(_groups, notification));
            return Task.CompletedTask;
        }

        public Task OrderReceived(PodOrderDto order)
        {
            _owner.OrdersReceived.Add(new BroadcastRecord<PodOrderDto>(_groups, order));
            return Task.CompletedTask;
        }

        public Task OrderStatusChanged(PodOrderDto order)
        {
            _owner.OrderStatusChanges.Add(new BroadcastRecord<PodOrderDto>(_groups, order));
            return Task.CompletedTask;
        }

        public Task ExtensionRequested(ExtensionRequestDto request)
        {
            _owner.ExtensionsRequested.Add(new BroadcastRecord<ExtensionRequestDto>(_groups, request));
            return Task.CompletedTask;
        }

        public Task ExtensionResolved(ExtensionRequestDto request)
        {
            _owner.ExtensionsResolved.Add(new BroadcastRecord<ExtensionRequestDto>(_groups, request));
            return Task.CompletedTask;
        }
    }
}
