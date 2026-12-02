using Hampcoders.Electrolink.API.Notifications.Infrastructure.Email;
using Hampcoders.Electrolink.API.Notifications.Application;
using Hampcoders.Electrolink.API.Notifications.Domain.Model;
using Hampcoders.Electrolink.API.Notifications.Domain.Repositories;
using Hampcoders.Electrolink.API.Notifications.Infrastructure.Dispatch;
using Hampcoders.Electrolink.API.Notifications.Infrastructure.Persistence;
using Hampcoders.Electrolink.API.Notifications.Infrastructure.Realtime;
using Hampcoders.Electrolink.API.Notifications.Infrastructure.Webhooks;
using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.Notifications.Infrastructure.Configuration;

public static class NotificationsServiceCollectionExtensions
{
    /// <summary>Notifications: store routes, realtime hub, email/SMS/webhook channels with a durable, retried dispatch queue.</summary>
    public static IServiceCollection AddNotifications(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddEmailDelivery(configuration);
        services.AddScoped<IStoreNotificationPreferenceRepository, StoreNotificationPreferenceRepository>();
        services.AddScoped<StoreNotificationPreferenceService>();
        services.AddScoped<IStoreNotificationRoutesFacade, StoreNotificationRoutesFacade>();
        // Hub payloads use the same enum policy as the REST API (member names, not numbers).
        services.AddSignalR().AddJsonProtocol(options =>
            options.PayloadSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
        services.AddScoped<IStoreRealtimeChannel, SignalRStoreRealtimeAdapter>();
        services.AddScoped<IStoreManagerNotifier, StoreManagerNotifier>();
        // Alert routing: persisted queue for external channels, read by the dispatch worker.
        services.AddScoped<IAlertRoutingPolicyPort, StoreRoutingPolicyAdapter>();
        services.AddScoped<IChannelOrderPort, ChannelOrderAdapter>();
        services.AddScoped<IAlertDispatchRepository, AlertDispatchRepository>();
        services.AddScoped<IAlertNotificationsFacade, AlertDispatcher>();
        services.Configure<AlertProviderSettings>(configuration.GetSection("Notifications"));
        services.Configure<CriticalEscalationSettings>(configuration.GetSection("Notifications:CriticalEscalation"));
        services.AddScoped<N8nNotificationRelay>();
        services.AddScoped<IExternalAlertChannel, EmailAlertChannel>();
        // Third-party providers: HTTP SMS gateway when configured (otherwise SMS are logged) and signed webhooks.
        if (string.IsNullOrWhiteSpace(configuration["Notifications:Sms:GatewayUrl"]))
            services.AddScoped<IExternalAlertChannel, LoggingSmsAlertChannel>();
        else
            services.AddScoped<IExternalAlertChannel, HttpSmsGatewayAlertChannel>();
        services.AddHttpClient(nameof(HttpSmsGatewayAlertChannel));
        services.AddHttpClient(WebhookAlertChannel.ClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddScoped<IExternalAlertChannel, WebhookAlertChannel>();
        // GET /api/v1/notification-channels: DELIVERED vs LOG_ONLY per channel, derived from the registrations above.
        services.AddScoped<INotificationChannelReadinessPort, NotificationChannelReadinessAdapter>();
        services.AddScoped<NotificationChannelReadinessQueryService>();
        services.AddScoped<StoreNotificationTestService>();
        services.AddHostedService<AlertDispatchWorker>();

        // n8n automation: transactional webhook outbox, signed delivery, retries with backoff.
        services.AddOptions<N8nSettings>().Bind(configuration.GetSection(N8nSettings.Section))
            .Validate(s => N8nEndpointPolicy.Validate(s, WebhookEvents.All).Count == 0,
                "Invalid N8n configuration: check N8n:BaseUrl, N8n:Routes and N8n:SigningSecret.")
            .ValidateOnStart();
        services.AddHttpClient(N8nWebhookDispatcher.ClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddScoped<IWebhookDeliveryRepository, WebhookDeliveryRepository>();
        services.AddScoped<IWebhookEventPublisher, WebhookOutbox>();
        services.AddScoped<N8nWebhookDispatcher>();
        services.AddHostedService<WebhookDeliveryWorker>();
        return services;
    }
}
