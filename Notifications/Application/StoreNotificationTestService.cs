using Hampcoders.Electrolink.API.Notifications.Domain.Model;
using Hampcoders.Electrolink.API.Notifications.Domain.Repositories;
using Hampcoders.Electrolink.API.Notifications.Infrastructure.Dispatch;
using Hampcoders.Electrolink.API.Profiles.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
namespace Hampcoders.Electrolink.API.Notifications.Application;

/// <param name="ActorEmail">Default recipient of an EMAIL test.</param>
public sealed record SendTestNotificationCommand(UserId Actor, string ActorEmail, string StoreId, string Channel,
    string? RecipientEmail, string? RecipientPhone);

/// <param name="Status">QUEUED (handed to n8n, which delivers it) or SENT (delivered directly through SMTP / the SMS gateway).</param>
/// <param name="Provider">SMTP, SMS_GATEWAY or N8N.</param>
/// <param name="Recipient">Masked destination.</param>
public sealed record TestNotificationResult(string DispatchId, string StoreId, string Channel, string Provider, string Status, string Recipient);

/// <summary>The channel only writes to the server log in this deployment, so a test would reach nobody.</summary>
public sealed class NotificationChannelUnavailableException(string channel)
    : Exception($"{channel} has no delivery provider configured (no SMTP / SMS gateway and n8n is not active).");

/// <summary>Lets a manager verify end-to-end delivery of EMAIL / SMS (through n8n or a direct provider) before a real incident.</summary>
public sealed class StoreNotificationTestService(IStoreAccessFacade access, IProfilesContextFacade profiles,
    IEnumerable<IExternalAlertChannel> channels, IWebhookDeliveryRepository outbox)
{
    public async Task<TestNotificationResult> Handle(SendTestNotificationCommand command, CancellationToken ct)
    {
        var channelName = (command.Channel ?? "").Trim().ToUpperInvariant();
        if (channelName is not (NotificationChannel.Email or NotificationChannel.Sms))
            throw new ArgumentException("channel must be EMAIL or SMS.");
        var store = await access.RequireStore(command.Actor, command.StoreId, ct);

        string? profileName = null, profilePhone = null;
        var claims = await profiles.GetProfileClaimsAsync(command.Actor.Value);
        if (claims != null)
        {
            profileName = await profiles.GetProfileFullNameAsync(claims.Value.ProfileId);
            profilePhone = channelName == NotificationChannel.Sms && string.IsNullOrWhiteSpace(command.RecipientPhone)
                ? await profiles.GetProfilePhoneAsync(claims.Value.ProfileId) : null;
        }
        var destination = channelName == NotificationChannel.Email
            ? StoreNotificationPreference.NormalizeDestination(channelName, string.IsNullOrWhiteSpace(command.RecipientEmail) ? command.ActorEmail : command.RecipientEmail)
            : StoreNotificationPreference.NormalizeDestination(channelName, string.IsNullOrWhiteSpace(command.RecipientPhone) ? profilePhone : command.RecipientPhone);
        if (destination == null) throw new ArgumentException("recipient is required.");

        var channel = channels.FirstOrDefault(c => c.Channel == channelName);
        if (channel is not { IsConfigured: true }) throw new NotificationChannelUnavailableException(channelName);
        var viaN8n = channel is not HttpSmsGatewayAlertChannel && !(channel is EmailAlertChannel { ViaSmtp: true });

        var dispatchId = "test-" + Guid.NewGuid().ToString("N");
        var now = DateTime.UtcNow;
        var recipient = new NotificationRecipient(command.Actor.Value, profileName, NotificationRecipientRole.StoreManager,
            channelName == NotificationChannel.Email ? destination : null, channelName == NotificationChannel.Sms ? destination : null);
        var message = new ExternalAlertMessage($"[Electrolink] Test notification - {store.Name}",
            $"This is a test notification from Electrolink for {store.Name}. If you received it, alerts routed to {channelName} will reach you.",
            new ExternalAlertDetails("", store.StoreId, store.Name, "", "", "", "TEST", "NON_CRITICAL", false, now),
            new DispatchContext(dispatchId, store.StoreId, null, recipient, IsTest: true));
        await channel.DeliverAsync(destination, message, ct);
        await outbox.Save(ct); // commits the n8n outbox row (no-op when delivered directly)
        return new TestNotificationResult(dispatchId, store.StoreId, channelName, viaN8n ? "N8N" : channelName == "EMAIL" ? "SMTP" : "SMS_GATEWAY",
            viaN8n ? "QUEUED" : "SENT", AlertDispatcher.Mask(channelName, destination));
    }
}
