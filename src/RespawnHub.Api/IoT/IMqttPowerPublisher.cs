namespace RespawnHub.Api.IoT;

/// <summary>
/// Publishes power commands to TV smart-plug MQTT topics (<c>lounge/{branchId}/pod/{podId}/tv/power</c>)
/// so HDMI-CEC transitions PS5/Xbox consoles safely into Rest Mode without cutting console power.
/// </summary>
public interface IMqttPowerPublisher
{
    /// <summary>
    /// Publishes a power payload (e.g., <c>"OFF"</c> or <c>"ON"</c>) to the given TV smart-plug topic.
    /// Returns <see langword="true"/> if published (or logged in dry-run mode); <see langword="false"/> if the broker is unreachable.
    /// </summary>
    Task<bool> PublishPowerCommandAsync(string topic, string payload, CancellationToken cancellationToken = default);
}

public static class MqttPowerPublisherExtensions
{
    public static Task<bool> TurnOffTvAsync(
        this IMqttPowerPublisher publisher,
        string topic,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(publisher);
        return publisher.PublishPowerCommandAsync(topic, MqttTopicFormatter.PowerOffPayload, cancellationToken);
    }

    public static Task<bool> TurnOffTvAsync(
        this IMqttPowerPublisher publisher,
        string branchId,
        Guid podId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(publisher);
        var topic = MqttTopicFormatter.FormatTvPowerTopic(branchId, podId);
        return publisher.PublishPowerCommandAsync(topic, MqttTopicFormatter.PowerOffPayload, cancellationToken);
    }

    public static Task<bool> TurnOffTvAsync(
        this IMqttPowerPublisher publisher,
        string branchId,
        string podId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(publisher);
        var topic = MqttTopicFormatter.FormatTvPowerTopic(branchId, podId);
        return publisher.PublishPowerCommandAsync(topic, MqttTopicFormatter.PowerOffPayload, cancellationToken);
    }

    public static Task<bool> TurnOnTvAsync(
        this IMqttPowerPublisher publisher,
        string topic,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(publisher);
        return publisher.PublishPowerCommandAsync(topic, MqttTopicFormatter.PowerOnPayload, cancellationToken);
    }

    public static Task<bool> TurnOnTvAsync(
        this IMqttPowerPublisher publisher,
        string branchId,
        Guid podId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(publisher);
        var topic = MqttTopicFormatter.FormatTvPowerTopic(branchId, podId);
        return publisher.PublishPowerCommandAsync(topic, MqttTopicFormatter.PowerOnPayload, cancellationToken);
    }

    public static Task<bool> TurnOnTvAsync(
        this IMqttPowerPublisher publisher,
        string branchId,
        string podId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(publisher);
        var topic = MqttTopicFormatter.FormatTvPowerTopic(branchId, podId);
        return publisher.PublishPowerCommandAsync(topic, MqttTopicFormatter.PowerOnPayload, cancellationToken);
    }
}
