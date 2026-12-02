using Hampcoders.Electrolink.API.IoTDevices.Application;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Repositories;
using Hampcoders.Electrolink.API.IoTDevices.Infrastructure.Jobs;
using Hampcoders.Electrolink.API.IoTDevices.Infrastructure.Persistence;
using Hampcoders.Electrolink.API.IoTDevices.Infrastructure.Security;
using Hampcoders.Electrolink.API.IoTDevices.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.IoTDevices.Infrastructure.Configuration;

public static class IoTDevicesServiceCollectionExtensions
{
    /// <summary>Device registry, X-Device-Key authentication and the connectivity monitor. Requires the store-management persistence.</summary>
    public static IServiceCollection AddIoTDevices(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<IoTDeviceSettings>(configuration.GetSection("IoT"));
        services.AddScoped<IDeviceRepository, DeviceRepository>();
        services.AddSingleton<IDeviceKeyVault, AesGcmDeviceKeyVault>();
        services.AddScoped<DeviceRegistryService>();
        services.AddScoped<IDeviceCredentialAuthenticator, DeviceCredentialAuthenticator>();
        services.AddScoped<IIoTDeviceFacade, IoTDeviceFacade>();
        services.AddScoped<DeviceConnectivitySweep>();
        services.AddHostedService<DeviceConnectivityMonitor>();
        return services;
    }
}
