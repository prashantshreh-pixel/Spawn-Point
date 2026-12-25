using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace RespawnHub.Api.IoT;

public static class IoTServiceCollectionExtensions
{
    public static IServiceCollection AddIoTAutomation(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<MqttOptions>(configuration.GetSection(MqttOptions.SectionName));
        services.AddSingleton<ISessionStateStore, EfCoreSessionStateStore>();
        services.AddSingleton<IMqttPowerPublisher, MqttPowerPublisher>();
        services.AddSingleton<SessionMonitorWorker>();
        services.AddHostedService(sp => sp.GetRequiredService<SessionMonitorWorker>());

        return services;
    }
}
