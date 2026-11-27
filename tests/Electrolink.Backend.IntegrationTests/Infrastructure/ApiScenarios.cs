using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Electrolink.Backend.IntegrationTests.Infrastructure;

public sealed record Session(string UserId, string Token, string RefreshToken);
public sealed record MonitoredEquipment(string StoreId, string AreaId, string EquipmentId, string DeviceKey);

/// <summary>Builds the users and data the HTTP tests need, through the public API only.</summary>
public static class ApiScenarios
{
    public const string Password = "Integration-Test-Pass-1";
    public const string WorkerPin = "4826";

    private static int _sequence = Random.Shared.Next(10_000_000, 80_000_000);

    /// <summary>A fresh 8-digit DNI, unique within the test run.</summary>
    public static string NextDni() => Interlocked.Increment(ref _sequence).ToString("D8");

    public static async Task<Session> SignUpManagerAsync(HttpClient client)
    {
        var email = $"manager-{Guid.NewGuid():N}@example.com";
        var response = await client.PostAsJsonAsync("/api/v1/auth/sign-up",
            new { email, password = Password, passwordConfirmation = Password, role = "Manager" });
        var body = await ReadJsonAsync(response, HttpStatusCode.Created);
        return new(body["userId"]!.GetValue<string>(), body["token"]!.GetValue<string>(), body["refreshToken"]!.GetValue<string>());
    }

    /// <summary>The body of a valid POST /profiles/me/complete; every field is a string.</summary>
    public static Dictionary<string, string> CompleteProfileBody(string dni) => new()
    {
        ["firstName"] = "Ana",
        ["lastName"] = "Quispe",
        ["phoneNumber"] = "+51987654321",
        ["dni"] = dni,
        ["dateOfBirth"] = "1990-05-10",
        ["street"] = "Av. Arequipa",
        ["number"] = "1200",
        ["district"] = "Lince",
        ["city"] = "Lima",
        ["country"] = "PE",
        ["postalCode"] = "15046",
    };

    /// <summary>Completes the manager's profile and returns the access token from X-Refreshed-Token (or the old one).</summary>
    public static async Task<string> CompleteProfileAsync(HttpClient client, string token, Dictionary<string, string> body)
    {
        using var request = Authorized(HttpMethod.Post, "/api/v1/profiles/me/complete", token, body);
        using var response = await client.SendAsync(request);
        await ReadJsonAsync(response, HttpStatusCode.Created);
        return response.Headers.TryGetValues("X-Refreshed-Token", out var values) ? values.First() : token;
    }

    /// <summary>Manager with a completed profile, a store and a provisioned worker; returns both sessions.</summary>
    public static async Task<(Session Manager, string WorkerDni, string StoreId)> ManagerWithWorkerAsync(HttpClient client)
    {
        var manager = await SignUpManagerAsync(client);
        var token = await CompleteProfileAsync(client, manager.Token, CompleteProfileBody(NextDni()));

        using var storeRequest = Authorized(HttpMethod.Post, "/api/v1/stores", token,
            new { name = $"Store {Guid.NewGuid():N}"[..20], address = "Av. Larco 345, Miraflores" });
        using var storeResponse = await client.SendAsync(storeRequest);
        var storeId = (await ReadJsonAsync(storeResponse, HttpStatusCode.Created))["id"]!.GetValue<string>();

        var workerDni = NextDni();
        using var workerRequest = Authorized(HttpMethod.Post, $"/api/v1/stores/{storeId}/workers", token,
            new { dni = workerDni, fullName = "Jose Perez", pin = WorkerPin });
        using var workerResponse = await client.SendAsync(workerRequest);
        await ReadJsonAsync(workerResponse, HttpStatusCode.Created);

        return (manager with { Token = token }, workerDni, storeId);
    }

    public static async Task<string> CreateAreaAsync(HttpClient client, string token, string storeId, string name)
    {
        using var request = Authorized(HttpMethod.Post, $"/api/v1/stores/{storeId}/areas", token, new { name });
        using var response = await client.SendAsync(request);
        return (await ReadJsonAsync(response, HttpStatusCode.Created))["id"]!.GetValue<string>();
    }

    public static async Task<string> CreateEquipmentAsync(HttpClient client, string token, string storeId, string areaId, string name)
    {
        using var request = Authorized(HttpMethod.Post, $"/api/v1/stores/{storeId}/areas/{areaId}/equipment", token, new { name });
        using var response = await client.SendAsync(request);
        return (await ReadJsonAsync(response, HttpStatusCode.Created))["id"]!.GetValue<string>();
    }

    /// <summary>Area + equipment + registered ESP32 bound to it; returns the ids and the device key.</summary>
    public static async Task<MonitoredEquipment> MonitoredEquipmentAsync(HttpClient client, string token, string storeId)
    {
        var areaId = await CreateAreaAsync(client, token, storeId, "Kitchen");
        var equipmentId = await CreateEquipmentAsync(client, token, storeId, areaId, "Fryer");

        using var register = Authorized(HttpMethod.Post, $"/api/v1/stores/{storeId}/devices", token,
            new { serialNumber = $"ESP32-{Guid.NewGuid():N}"[..24], firmwareVersion = "1.0.0" });
        using var registered = await client.SendAsync(register);
        var credential = await ReadJsonAsync(registered, HttpStatusCode.Created);
        var deviceId = credential["device"]!["id"]!.GetValue<string>();
        var deviceKey = credential["deviceKey"]!.GetValue<string>();

        using var bind = Authorized(HttpMethod.Post, $"/api/v1/stores/{storeId}/areas/{areaId}/equipment/{equipmentId}/device-binding",
            token, new { deviceId });
        using var bound = await client.SendAsync(bind);
        await ReadJsonAsync(bound, HttpStatusCode.Created);
        return new(storeId, areaId, equipmentId, deviceKey);
    }

    /// <summary>One live reading: nominal electrical values plus the given earth-leakage current.</summary>
    public static async Task SendReadingAsync(HttpClient client, MonitoredEquipment equipment, DateTime capturedAtUtc, float leakageAmps)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/devices/me/readings")
        {
            Content = JsonContent.Create(new
            {
                readingId = $"r-{Guid.NewGuid():N}", timestamp = capturedAtUtc, voltage = 220f, current = 5f, powerFactor = 0.95f,
                frequency = 60f, leakageCurrentAmps = leakageAmps
            }),
        };
        request.Headers.Add("X-Device-Key", equipment.DeviceKey);
        using var response = await client.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.NoContent, $"reading: expected 204, got {(int)response.StatusCode}. Body: {raw}");
    }

    public static async Task<JsonObject> GetJsonAsync(HttpClient client, string url, string token, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = Authorized(HttpMethod.Get, url, token);
        using var response = await client.SendAsync(request);
        return await ReadJsonAsync(response, expected);
    }

    public static async Task<JsonObject> SendJsonAsync(HttpClient client, HttpMethod method, string url, string token, object? body,
        HttpStatusCode expected)
    {
        using var request = Authorized(method, url, token, body);
        using var response = await client.SendAsync(request);
        return await ReadJsonAsync(response, expected);
    }

    public static async Task<Session> WorkerSignInAsync(HttpClient client, string dni)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/worker/sign-in", new { dni, pin = WorkerPin });
        var body = await ReadJsonAsync(response, HttpStatusCode.OK);
        return new(body["userId"]!.GetValue<string>(), body["token"]!.GetValue<string>(), body["refreshToken"]!.GetValue<string>());
    }

    public static HttpRequestMessage Authorized(HttpMethod method, string url, string token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body);
        return request;
    }

    /// <summary>Asserts the status (showing the body when it differs) and parses the JSON body.</summary>
    public static async Task<JsonObject> ReadJsonAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected,
            $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri?.PathAndQuery}: expected {(int)expected}, got {(int)response.StatusCode}. Body: {raw}");
        return string.IsNullOrWhiteSpace(raw) ? new JsonObject() : JsonNode.Parse(raw)!.AsObject();
    }

    public static string? Str(this JsonObject json, string property) =>
        json[property] is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;
}
