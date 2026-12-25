using RespawnHub.Api.IoT;

namespace RespawnHub.Tests.TestDoubles;

public sealed record PublishedMqttCommand(string Topic, string Payload);

public sealed class FakeMqttPowerPublisher : IMqttPowerPublisher
{
    public List<PublishedMqttCommand> PublishedCommands { get; } = new();
    public bool ReturnResult { get; set; } = true;
    public Exception? ExceptionToThrow { get; set; }

    public Task<bool> PublishPowerCommandAsync(
        string topic,
        string payload,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ExceptionToThrow is not null)
        {
            throw ExceptionToThrow;
        }

        PublishedCommands.Add(new PublishedMqttCommand(topic, payload));
        return Task.FromResult(ReturnResult);
    }
}
