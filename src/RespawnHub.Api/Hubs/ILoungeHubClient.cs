using RespawnHub.Shared.Dtos;

namespace RespawnHub.Api.Hubs;

public interface ILoungeHubClient
{
    Task PodStatusChanged(PodStatusChangedDto notification);
    Task CountdownSync(CountdownSyncDto notification);
    Task FiveMinuteWarning(FiveMinuteWarningDto notification);
    Task OrderReceived(PodOrderDto order);
    Task OrderStatusChanged(PodOrderDto order);
    Task ExtensionRequested(ExtensionRequestDto request);
    Task ExtensionResolved(ExtensionRequestDto request);
}
