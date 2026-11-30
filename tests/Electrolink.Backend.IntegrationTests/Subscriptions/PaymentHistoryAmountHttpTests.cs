using System.Net;
using System.Text;
using System.Text.Json;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Aggregates;
using Microsoft.EntityFrameworkCore;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;
using UserId = Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects.UserId;

namespace Electrolink.Backend.IntegrationTests.Subscriptions;

/// <summary>Stripe amounts (minor units) are stored as they are and shown once, in major units, by the payment history.</summary>
[Collection(ApiCollection.Name)]
public sealed class PaymentHistoryAmountHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Paid_invoice_of_149_90_PEN_is_shown_as_149_90()
    {
        var manager = await SignUpManagerAsync(_client);
        var token = await CompleteProfileAsync(_client, manager.Token, CompleteProfileBody(NextDni()));
        var customerId = await CustomerIdOf(manager.UserId);
        var invoiceId = $"in_{Guid.NewGuid():N}";

        var webhook = await PostStripeEventAsync("invoice.payment_succeeded", new
        {
            id = invoiceId, @object = "invoice", billing_reason = "subscription_create", customer = customerId,
            subscription = $"sub_{Guid.NewGuid():N}", amount_paid = 14990, currency = "pen",
            lines = new { data = new[] { new { period = new { start = 1795800000L, end = 1798392000L },
                price = new { recurring = new { interval = "month" } } } } }
        });
        Assert.Equal(HttpStatusCode.OK, webhook);

        var history = await GetJsonAsync(_client, "/api/v1/subscriptions/me/payment-history", token);
        var payment = Assert.Single(history["items"]!.AsArray())!.AsObject();
        Assert.Equal(1L, history["totalItems"]!.GetValue<long>());
        Assert.Equal(invoiceId, payment.Str("stripeInvoiceId"));
        Assert.Equal(149.90m, payment["amountDecimal"]!.GetValue<decimal>());
        Assert.Equal("pen", payment.Str("currency"));
    }

    private Task<string> CustomerIdOf(string userId)
    {
        var id = UserId.From(userId);
        return WaitFor(() => factory.QueryDb(async db => (await db.Set<Subscription>().AsNoTracking()
            .Where(s => s.UserId == id).Select(s => s.StripeCustomerId).SingleOrDefaultAsync())?.Value));
    }

    private async Task<HttpStatusCode> PostStripeEventAsync(string type, object dataObject)
    {
        var json = JsonSerializer.Serialize(new { id = $"evt_{Guid.NewGuid():N}", type, data = new { @object = dataObject } });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/stripe")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Stripe-Signature", TestPaymentProvider.Signature);
        using var response = await _client.SendAsync(request);
        return response.StatusCode;
    }

    /// <summary>The BASIC subscription is created right after profile completion; give it a moment.</summary>
    private static async Task<string> WaitFor(Func<Task<string?>> read)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            if (await read() is { Length: > 0 } value) return value;
            await Task.Delay(100);
        }
        throw new TimeoutException("The subscription was not created.");
    }
}
