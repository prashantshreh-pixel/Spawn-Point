namespace RespawnHub.Api.IoT;

public sealed class MqttOptions
{
    public const string SectionName = "Mqtt";

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 1883;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string ClientIdPrefix { get; set; } = "respawnhub-api";
    public bool Enabled { get; set; } = true;
    public int PollIntervalSeconds { get; set; } = 1;
    public int CountdownSyncIntervalSeconds { get; set; } = 5;
    public int ConnectTimeoutSeconds { get; set; } = 3;
}
