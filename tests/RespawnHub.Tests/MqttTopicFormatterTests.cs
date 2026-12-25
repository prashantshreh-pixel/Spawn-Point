using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RespawnHub.Api.Data;
using RespawnHub.Api.IoT;
using RespawnHub.Api.Services;
using RespawnHub.Tests.TestDoubles;
using Xunit;

namespace RespawnHub.Tests;

public sealed class MqttTopicFormatterTests
{
    [Theory]
    [InlineData("main", "11111111-1111-1111-1111-111111111101", "lounge/main/pod/11111111-1111-1111-1111-111111111101/tv/power")]
    [InlineData("Downtown-West", "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", "lounge/downtown-west/pod/aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee/tv/power")]
    [InlineData("  branch_02  ", "01234567-89ab-cdef-0123-456789abcdef", "lounge/branch_02/pod/01234567-89ab-cdef-0123-456789abcdef/tv/power")]
    public void FormatTvPowerTopic_WithGuidPodId_ProducesExactNormalizedTopic(
        string branchId,
        string guidText,
        string expectedTopic)
    {
        var podId = Guid.Parse(guidText);

        var topic = MqttTopicFormatter.FormatTvPowerTopic(branchId, podId);

        Assert.Equal(expectedTopic, topic);
        Assert.True(MqttTopicFormatter.IsValidTvPowerTopic(topic));
    }

    [Theory]
    [InlineData("main", "pod-1", "lounge/main/pod/pod-1/tv/power")]
    [InlineData("NYC-Flagship", "PS5_04", "lounge/nyc-flagship/pod/ps5_04/tv/power")]
    [InlineData("  tokyo-shibuya ", "  pod-12  ", "lounge/tokyo-shibuya/pod/pod-12/tv/power")]
    public void FormatTvPowerTopic_WithStringPodId_ProducesExactNormalizedTopic(
        string branchId,
        string podId,
        string expectedTopic)
    {
        var topic = MqttTopicFormatter.FormatTvPowerTopic(branchId, podId);

        Assert.Equal(expectedTopic, topic);
        Assert.True(MqttTopicFormatter.IsValidTvPowerTopic(topic));
    }

    [Theory]
    [InlineData("", "pod-1")]
    [InlineData("   ", "pod-1")]
    [InlineData("main", "")]
    [InlineData("main", "   ")]
    [InlineData("main/sub", "pod-1")]
    [InlineData("main", "pod/1")]
    [InlineData("main+", "pod-1")]
    [InlineData("main#", "pod-1")]
    [InlineData("main", "pod+1")]
    [InlineData("main", "pod#1")]
    [InlineData("main branch", "pod-1")]
    [InlineData("main", "pod 1")]
    [InlineData("main\nbad", "pod-1")]
    [InlineData("main\rbad", "pod-1")]
    [InlineData("main\tbad", "pod-1")]
    [InlineData("main\0", "pod-1")]
    public void FormatTvPowerTopic_InvalidStringSegments_ThrowsArgumentException(string branchId, string podId)
    {
        Assert.Throws<ArgumentException>(() => MqttTopicFormatter.FormatTvPowerTopic(branchId, podId));
        Assert.False(MqttTopicFormatter.TryFormatTvPowerTopic(branchId, podId, out var topic));
        Assert.Null(topic);
    }

    [Fact]
    public void FormatTvPowerTopic_NullOrEmptyGuid_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => MqttTopicFormatter.FormatTvPowerTopic(null!, "pod-1"));
        Assert.Throws<ArgumentException>(() => MqttTopicFormatter.FormatTvPowerTopic("main", (string)null!));
        Assert.Throws<ArgumentException>(() => MqttTopicFormatter.FormatTvPowerTopic("main", Guid.Empty));
    }

    [Theory]
    [InlineData("lounge/main/pod/11111111-1111-1111-1111-111111111101/tv/power", true)]
    [InlineData("lounge/west/pod/pod-3/tv/power", true)]
    [InlineData("  lounge/main/pod/pod-1/tv/power  ", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("lounge/main/pod/pod-1/console/power", false)] // Never hard-cut console power!
    [InlineData("lounge/main/pod/pod-1/tv/status", false)]
    [InlineData("hub/main/pod/pod-1/tv/power", false)]
    [InlineData("lounge//pod/pod-1/tv/power", false)]
    [InlineData("lounge/main/pod//tv/power", false)]
    [InlineData("lounge/+/pod/pod-1/tv/power", false)]
    [InlineData("lounge/main/pod/#/tv/power", false)]
    [InlineData("lounge/main/pod/pod-1/tv/power/extra", false)]
    [InlineData("lounge/main/pod/pod 1/tv/power", false)]
    public void IsValidTvPowerTopic_EnforcesSafeTvPowerTopicContract(string? topic, bool expectedValid)
    {
        Assert.Equal(expectedValid, MqttTopicFormatter.IsValidTvPowerTopic(topic));
    }

    [Fact]
    public void ResolveTvPowerTopic_UsesValidConfiguredTopicOrFallsBackToExactFormattedTopic()
    {
        var podId = Guid.Parse("11111111-1111-1111-1111-111111111105");
        var validCustom = $"lounge/branch-x/pod/{podId:D}/tv/power";

        Assert.Equal(validCustom, MqttTopicFormatter.ResolveTvPowerTopic(validCustom, "main", podId));
        Assert.Equal($"lounge/main/pod/{podId:D}/tv/power", MqttTopicFormatter.ResolveTvPowerTopic(null, "main", podId));
        Assert.Equal($"lounge/main/pod/{podId:D}/tv/power", MqttTopicFormatter.ResolveTvPowerTopic("invalid/topic", "main", podId));
        Assert.Equal($"lounge/main/pod/{podId:D}/tv/power", MqttTopicFormatter.ResolveTvPowerTopic("lounge/main/pod/1/console/power", "main", podId));
    }

    [Fact]
    public async Task SeededPodsAndApiDefaultFormatter_ConformToExactMqttTopicContract()
    {
        var dbName = $"SeedMqttCheck_{Guid.NewGuid():N}";
        await using var sp = TestDbHelper.CreateServiceProvider(dbName);

        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RespawnDbContext>();
        await RespawnDbSeeder.SeedAsync(db);

        var pods = await db.Pods.AsNoTracking().ToListAsync();
        Assert.Equal(5, pods.Count);

        foreach (var pod in pods)
        {
            var expected = MqttTopicFormatter.FormatTvPowerTopic(pod.BranchId, pod.Id);
            Assert.Equal(expected, pod.MqttTopic);
            Assert.Equal(expected, LoungeMapping.FormatDefaultMqttTopic(pod.BranchId, pod.Id));
            Assert.True(MqttTopicFormatter.IsValidTvPowerTopic(pod.MqttTopic));
        }

        Assert.Equal("OFF", MqttTopicFormatter.PowerOffPayload);
        Assert.Equal("ON", MqttTopicFormatter.PowerOnPayload);
    }
}
