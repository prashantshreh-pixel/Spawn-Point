using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RespawnHub.Api.Data.Entities;
using RespawnHub.Api.Hubs;
using RespawnHub.Api.IoT;
using RespawnHub.Shared.Constants;
using Xunit;

namespace RespawnHub.Tests;

public sealed class ContractAlignmentTests
{
    [Fact]
    public void LoungeHubClientInterface_MatchesSharedHubConstantsOneToOne()
    {
        var interfaceMethods = typeof(ILoungeHubClient)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Select(m => m.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

        var expectedConstants = new[]
        {
            LoungeHubConstants.PodStatusChanged,
            LoungeHubConstants.CountdownSync,
            LoungeHubConstants.FiveMinuteWarning,
            LoungeHubConstants.OrderReceived,
            LoungeHubConstants.OrderStatusChanged,
            LoungeHubConstants.ExtensionRequested,
            LoungeHubConstants.ExtensionResolved
        }
        .OrderBy(n => n, StringComparer.Ordinal)
        .ToArray();

        Assert.Equal("/hubs/lounge", LoungeHubConstants.HubUrl);
        Assert.Equal(expectedConstants, interfaceMethods);
    }

    [Fact]
    public void LoungeHubServerMethods_MatchSharedHubConstants()
    {
        var hubMethods = typeof(LoungeHub)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(m => m.Name)
            .ToHashSet(StringComparer.Ordinal);

        Assert.Contains(LoungeHubConstants.JoinBranchGroup, hubMethods);
        Assert.Contains(LoungeHubConstants.LeaveBranchGroup, hubMethods);
        Assert.Contains(LoungeHubConstants.JoinPodGroup, hubMethods);
        Assert.Contains(LoungeHubConstants.LeavePodGroup, hubMethods);
    }

    [Theory]
    [InlineData(typeof(Pod))]
    [InlineData(typeof(GameSession))]
    [InlineData(typeof(MenuItem))]
    [InlineData(typeof(PodOrder))]
    [InlineData(typeof(ExtensionRequest))]
    public void AllCoreEntities_ExposeMultiBranchBranchIdAndLocationId(Type entityType)
    {
        var branchProp = entityType.GetProperty("BranchId");
        var locationProp = entityType.GetProperty("LocationId");

        Assert.NotNull(branchProp);
        Assert.Equal(typeof(string), branchProp!.PropertyType);
        Assert.NotNull(locationProp);
        Assert.Equal(typeof(string), locationProp!.PropertyType);
    }

    [Fact]
    public async Task MqttPowerPublisher_DryRunMode_AcceptsSafeTvTopicAndRejectsUnsafeTopic()
    {
        await using var publisher = new MqttPowerPublisher(
            Options.Create(new MqttOptions { Enabled = false }),
            NullLogger<MqttPowerPublisher>.Instance);

        var safeTopic = MqttTopicFormatter.FormatTvPowerTopic("main", Guid.Parse("11111111-1111-1111-1111-111111111101"));
        var published = await publisher.TurnOffTvAsync(safeTopic);
        Assert.True(published);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            publisher.PublishPowerCommandAsync("lounge/main/pod/1/console/power", "OFF"));
    }

    [Fact]
    public void AddIoTAutomation_RegistersAllRequiredServicesAndHostedWorker()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Mqtt:Host"] = "localhost",
                ["Mqtt:Port"] = "1883",
                ["Mqtt:Enabled"] = "false",
                ["Mqtt:PollIntervalSeconds"] = "2",
                ["Mqtt:CountdownSyncIntervalSeconds"] = "5"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSignalR();
        services.AddIoTAutomation(config);

        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<MqttOptions>>().Value;
        Assert.False(options.Enabled);
        Assert.Equal(2, options.PollIntervalSeconds);
        Assert.NotNull(provider.GetRequiredService<ISessionStateStore>());
        Assert.NotNull(provider.GetRequiredService<IMqttPowerPublisher>());
        Assert.NotNull(provider.GetRequiredService<SessionMonitorWorker>());
        Assert.Contains(provider.GetServices<IHostedService>(), svc => svc is SessionMonitorWorker);
    }
}
