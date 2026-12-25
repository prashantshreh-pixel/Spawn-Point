using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Client;
using MQTTnet.Protocol;

namespace RespawnHub.Api.IoT;

/// <summary>
/// Resilient MQTTnet (4.3.7.1207) publisher for TV smart-plug power commands.
/// Connects lazily on publish and reconnects automatically when the broker becomes available,
/// never crashing host startup or the background timer loop if no local broker is running.
/// </summary>
public sealed class MqttPowerPublisher : IMqttPowerPublisher, IAsyncDisposable, IDisposable
{
    private readonly MqttOptions _options;
    private readonly ILogger<MqttPowerPublisher> _logger;
    private readonly IMqttClient _client;
    private readonly SemaphoreSlim _publishLock = new(1, 1);
    private readonly string _clientId;
    private bool _disposed;

    public MqttPowerPublisher(IOptions<MqttOptions> options, ILogger<MqttPowerPublisher> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _options = options.Value;
        _logger = logger;
        _client = new MqttFactory().CreateMqttClient();

        var prefix = string.IsNullOrWhiteSpace(_options.ClientIdPrefix)
            ? "respawnhub-api"
            : _options.ClientIdPrefix.Trim();
        _clientId = $"{prefix}-{Guid.NewGuid():N}";
    }

    public async Task<bool> PublishPowerCommandAsync(
        string topic,
        string payload,
        CancellationToken cancellationToken = default)
    {
        if (!MqttTopicFormatter.IsValidTvPowerTopic(topic))
        {
            throw new ArgumentException(
                $"Invalid TV smart-plug MQTT topic '{topic}'. Expected format: lounge/{{branchId}}/pod/{{podId}}/tv/power.",
                nameof(topic));
        }

        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new ArgumentException("MQTT payload cannot be null or whitespace.", nameof(payload));
        }

        var normalizedTopic = topic.Trim();
        var normalizedPayload = payload.Trim();

        if (!_options.Enabled)
        {
            _logger.LogInformation(
                "[MQTT Dry-Run] Publishing '{Payload}' to '{Topic}' skipped because Mqtt:Enabled is false.",
                normalizedPayload,
                normalizedTopic);
            return true;
        }

        if (_disposed)
        {
            _logger.LogWarning(
                "MQTT publisher has been disposed; skipping '{Payload}' publish to '{Topic}'.",
                normalizedPayload,
                normalizedTopic);
            return false;
        }

        await _publishLock.WaitAsync(cancellationToken);
        try
        {
            if (_disposed)
            {
                return false;
            }

            if (!await EnsureConnectedAsync(normalizedTopic, normalizedPayload, cancellationToken))
            {
                return false;
            }

            var message = new MqttApplicationMessageBuilder()
                .WithTopic(normalizedTopic)
                .WithPayload(normalizedPayload)
                .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                .WithRetainFlag(false)
                .Build();

            using var publishCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            publishCts.CancelAfter(GetTimeout());

            var result = await _client.PublishAsync(message, publishCts.Token);
            if (result.IsSuccess)
            {
                if (string.Equals(normalizedPayload, MqttTopicFormatter.PowerOffPayload, StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogInformation(
                        "Published safe HDMI-CEC Rest Mode shutdown '{Payload}' to TV smart-plug topic '{Topic}'.",
                        normalizedPayload,
                        normalizedTopic);
                }
                else
                {
                    _logger.LogInformation(
                        "Published '{Payload}' to TV smart-plug topic '{Topic}'.",
                        normalizedPayload,
                        normalizedTopic);
                }

                return true;
            }

            _logger.LogWarning(
                "MQTT broker rejected publish of '{Payload}' to '{Topic}' (ReasonCode={ReasonCode}, Reason={ReasonString}).",
                normalizedPayload,
                normalizedTopic,
                result.ReasonCode,
                result.ReasonString);
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Failed to publish MQTT payload '{Payload}' to '{Topic}' via {Host}:{Port}. Host will continue running and reconnect automatically when the broker is available.",
                normalizedPayload,
                normalizedTopic,
                _options.Host,
                _options.Port);
            return false;
        }
        finally
        {
            _publishLock.Release();
        }
    }

    private async Task<bool> EnsureConnectedAsync(
        string topic,
        string payload,
        CancellationToken cancellationToken)
    {
        if (_client.IsConnected)
        {
            return true;
        }

        var host = string.IsNullOrWhiteSpace(_options.Host) ? "localhost" : _options.Host.Trim();
        var port = _options.Port > 0 ? _options.Port : 1883;
        var timeout = GetTimeout();

        var builder = new MqttClientOptionsBuilder()
            .WithClientId(_clientId)
            .WithTcpServer(host, port)
            .WithCleanSession()
            .WithTimeout(timeout);

        if (!string.IsNullOrWhiteSpace(_options.Username))
        {
            builder.WithCredentials(_options.Username, _options.Password);
        }

        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        connectCts.CancelAfter(timeout);

        try
        {
            var connectResult = await _client.ConnectAsync(builder.Build(), connectCts.Token);
            if (connectResult.ResultCode == MqttClientConnectResultCode.Success)
            {
                _logger.LogInformation(
                    "Connected MQTT client '{ClientId}' to broker {Host}:{Port}.",
                    _clientId,
                    host,
                    port);
                return true;
            }

            _logger.LogWarning(
                "MQTT broker {Host}:{Port} refused connection (ResultCode={ResultCode}) while publishing '{Payload}' to '{Topic}'.",
                host,
                port,
                connectResult.ResultCode,
                payload,
                topic);
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "MQTT broker {Host}:{Port} is unreachable; could not publish '{Payload}' to '{Topic}'.",
                host,
                port,
                payload,
                topic);
            return false;
        }
    }

    private TimeSpan GetTimeout() => TimeSpan.FromSeconds(Math.Clamp(_options.ConnectTimeoutSeconds, 1, 30));

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        await _publishLock.WaitAsync();
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (_client.IsConnected)
            {
                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    await _client.DisconnectAsync(new MqttClientDisconnectOptions(), cts.Token);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Ignoring error while disconnecting MQTT client during shutdown.");
                }
            }

            _client.Dispose();
        }
        finally
        {
            _publishLock.Release();
            _publishLock.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _client.Dispose();
        }
        catch
        {
            // Ignore cleanup exceptions during synchronous dispose.
        }
        finally
        {
            _publishLock.Dispose();
        }
    }
}
