using Hampcoders.Electrolink.API.Shared.Infrastructure.ExternalProviders;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Interfaces;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Services;

namespace Hampcoders.Electrolink.API.Shared.Infrastructure;

public static class ExternalProvidersExtensions
{
    public static IServiceCollection AddExternalProviders(this IServiceCollection services, IConfiguration configuration)
    {
        AddFileStorageProvider(services, configuration);
        AddFileStorageService(services);
        return services;
    }


    private static void AddFileStorageProvider(IServiceCollection services, IConfiguration configuration)
    {
        var provider = configuration["ExternalProviders:FileStorage"] ?? "cloudinary";
        switch (provider.ToLowerInvariant())
        {
            case "cloudinary":
                services.Configure<CloudinarySettings>(configuration.GetSection("Cloudinary"));
                services.AddScoped<IFileStorageProvider, CloudinaryFileStorageProvider>();
                break;
            case "disabled":
                services.AddScoped<IFileStorageProvider, NullFileStorageProvider>();
                break;
            default:
                throw new InvalidOperationException(
                    $"Unknown file storage provider: '{provider}'. Supported: cloudinary, disabled");
        }
    }


    private static void AddFileStorageService(IServiceCollection services)
    {
        services.AddScoped<IFileStorageService, FileStorageService>();
    }
}
