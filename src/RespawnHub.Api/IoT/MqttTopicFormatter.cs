namespace RespawnHub.Api.IoT;

/// <summary>
/// Deterministic formatter and validator for safe TV smart-plug MQTT topics.
/// Always targets TV power (<c>lounge/{branchId}/pod/{podId}/tv/power</c>) so HDMI-CEC puts
/// consoles into Rest Mode safely instead of hard-cutting console AC power.
/// </summary>
public static class MqttTopicFormatter
{
    public const string PowerOffPayload = "OFF";
    public const string PowerOnPayload = "ON";

    private const string LoungeSegment = "lounge";
    private const string PodSegment = "pod";
    private const string TvSegment = "tv";
    private const string PowerSegment = "power";

    public static string FormatTvPowerTopic(string branchId, Guid podId)
    {
        if (podId == Guid.Empty)
        {
            throw new ArgumentException("Pod ID cannot be an empty GUID.", nameof(podId));
        }

        return FormatTvPowerTopic(branchId, podId.ToString("D"));
    }

    public static string FormatTvPowerTopic(string branchId, string podId)
    {
        var normalizedBranch = NormalizeSegment(branchId, nameof(branchId));
        var normalizedPod = NormalizeSegment(podId, nameof(podId));

        return $"{LoungeSegment}/{normalizedBranch}/{PodSegment}/{normalizedPod}/{TvSegment}/{PowerSegment}";
    }

    public static bool TryFormatTvPowerTopic(string? branchId, string? podId, out string? topic)
    {
        topic = null;

        if (!TryNormalizeSegment(branchId, out var normalizedBranch) ||
            !TryNormalizeSegment(podId, out var normalizedPod))
        {
            return false;
        }

        topic = $"{LoungeSegment}/{normalizedBranch}/{PodSegment}/{normalizedPod}/{TvSegment}/{PowerSegment}";
        return true;
    }

    public static bool IsValidTvPowerTopic(string? topic)
    {
        if (string.IsNullOrWhiteSpace(topic))
        {
            return false;
        }

        var trimmed = topic.Trim();

        foreach (var ch in trimmed)
        {
            if (ch is '+' or '#' or '\0' || char.IsWhiteSpace(ch) || char.IsControl(ch))
            {
                return false;
            }
        }

        var segments = trimmed.Split('/', StringSplitOptions.None);
        if (segments.Length != 6)
        {
            return false;
        }

        return string.Equals(segments[0], LoungeSegment, StringComparison.Ordinal) &&
               segments[1].Length > 0 &&
               string.Equals(segments[2], PodSegment, StringComparison.Ordinal) &&
               segments[3].Length > 0 &&
               string.Equals(segments[4], TvSegment, StringComparison.Ordinal) &&
               string.Equals(segments[5], PowerSegment, StringComparison.Ordinal);
    }

    public static string ResolveTvPowerTopic(string? configuredTopic, string branchId, Guid podId)
    {
        if (IsValidTvPowerTopic(configuredTopic))
        {
            return configuredTopic!.Trim();
        }

        return FormatTvPowerTopic(branchId, podId);
    }

    public static string ResolveTvPowerTopic(string? configuredTopic, string branchId, string podId)
    {
        if (IsValidTvPowerTopic(configuredTopic))
        {
            return configuredTopic!.Trim();
        }

        return FormatTvPowerTopic(branchId, podId);
    }

    private static string NormalizeSegment(string? segment, string paramName)
    {
        if (string.IsNullOrWhiteSpace(segment))
        {
            throw new ArgumentException($"MQTT topic segment '{paramName}' cannot be null or whitespace.", paramName);
        }

        var trimmed = segment.Trim();

        foreach (var ch in trimmed)
        {
            if (ch is '/' or '+' or '#' or '\0' || char.IsWhiteSpace(ch) || char.IsControl(ch))
            {
                throw new ArgumentException(
                    $"MQTT topic segment '{paramName}' contains invalid character '{ch}'.",
                    paramName);
            }
        }

        return trimmed.ToLowerInvariant();
    }

    private static bool TryNormalizeSegment(string? segment, out string normalized)
    {
        normalized = string.Empty;

        if (string.IsNullOrWhiteSpace(segment))
        {
            return false;
        }

        var trimmed = segment.Trim();

        foreach (var ch in trimmed)
        {
            if (ch is '/' or '+' or '#' or '\0' || char.IsWhiteSpace(ch) || char.IsControl(ch))
            {
                return false;
            }
        }

        normalized = trimmed.ToLowerInvariant();
        return true;
    }
}
