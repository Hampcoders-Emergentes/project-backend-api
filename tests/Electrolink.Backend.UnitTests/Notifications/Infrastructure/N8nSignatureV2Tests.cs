using System.Security.Cryptography;
using System.Text;
using Hampcoders.Electrolink.API.Notifications.Infrastructure.Webhooks;

namespace Electrolink.Backend.UnitTests.Notifications.Infrastructure;

public sealed class N8nSignatureV2Tests
{
    [Fact]
    public void SignWithTimestamp_is_HMAC_SHA256_of_timestamp_dot_body()
    {
        const string secret = "integration-secret-0123456789abcdef";
        const string timestamp = "1795814123";
        var body = Encoding.UTF8.GetBytes("""{"id":"evt-1","event":"alert.critical.created"}""");

        // What a receiver (an n8n Crypto node) computes: HMAC-SHA256 over the string "<timestamp>.<raw body>", hex, lower case.
        var expected = "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes(timestamp + "." + Encoding.UTF8.GetString(body)))).ToLowerInvariant();

        Assert.Equal(expected, N8nWebhookDispatcher.SignWithTimestamp(secret, timestamp, body));
        Assert.NotEqual(N8nWebhookDispatcher.Sign(secret, body), N8nWebhookDispatcher.SignWithTimestamp(secret, timestamp, body));
    }
}
