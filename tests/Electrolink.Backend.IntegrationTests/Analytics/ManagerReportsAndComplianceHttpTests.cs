using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.Analytics;

/// <summary>Cost projection flags, compliance sensor coverage, certificate files and queued report generation.</summary>
[Collection(ApiCollection.Name)]
public sealed class ManagerReportsAndComplianceHttpTests(ElectroLinkApiFactory factory)
{
    private static readonly byte[] PdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj << /Type /Catalog >> endobj\ntrailer << >>\n%%EOF\n");
    private static readonly byte[] PngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52];
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Cost_projection_flags_a_preliminary_estimate_and_an_outdated_tariff()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var tariff = factory.Services.GetRequiredService<IConfiguration>();
        tariff[$"Analytics:UtilityRate:Stores:{storeId}:LastUpdatedUtc"] = DateTime.UtcNow.AddDays(-10).ToString("O");

        var fresh = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/analytics/cost-projection", manager.Token);
        // A new store has no complete day with readings: preliminary, with a date to query again.
        Assert.True(fresh["isPreliminary"]!.GetValue<bool>());
        Assert.NotNull(fresh.Str("recommendedRequeryDate"));
        Assert.True(DateOnly.Parse(fresh.Str("recommendedRequeryDate")!) > DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)));
        Assert.False(fresh["isStaleTariff"]!.GetValue<bool>());
        Assert.NotNull(fresh.Str("tariffLastUpdatedUtc"));
        Assert.NotNull(fresh["projectedCost"]);

        tariff[$"Analytics:UtilityRate:Stores:{storeId}:LastUpdatedUtc"] = DateTime.UtcNow.AddDays(-400).ToString("O");
        var stale = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/analytics/cost-projection", manager.Token);
        Assert.True(stale["isStaleTariff"]!.GetValue<bool>());
        Assert.NotNull(stale["projectedCost"]); // still estimated with the latest available rates
    }

    [Fact]
    public async Task Compliance_score_reports_sensor_coverage_and_warns_when_partial()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var monitored = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        await SendReadingAsync(_client, monitored, DateTime.UtcNow.AddSeconds(-5), 0f);
        var withoutSensor = await CreateEquipmentAsync(_client, manager.Token, storeId, monitored.AreaId, "Oven");

        var partial = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/compliance/score", manager.Token);
        Assert.Equal((50.0, 1, 2), (partial["sensorCoveragePercent"]!.GetValue<double>(), partial["monitoredEquipmentCount"]!.GetValue<int>(),
            partial["totalEquipmentCount"]!.GetValue<int>()));
        Assert.Contains("Partial monitoring coverage", partial.Str("coverageWarning"));
        var unmonitored = Assert.Single(partial["unmonitoredEquipment"]!.AsArray())!.AsObject();
        Assert.Equal((withoutSensor, "NO_SENSOR"), (unmonitored.Str("equipmentId"), unmonitored.Str("reason")));
        Assert.NotNull(partial["score"]);

        await SendJsonAsync(_client, HttpMethod.Delete, $"/api/v1/stores/{storeId}/areas/{monitored.AreaId}/equipment/{withoutSensor}",
            manager.Token, null, HttpStatusCode.NoContent);
        var full = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/compliance/score", manager.Token);
        Assert.Equal((100.0, 1, 1), (full["sensorCoveragePercent"]!.GetValue<double>(), full["monitoredEquipmentCount"]!.GetValue<int>(),
            full["totalEquipmentCount"]!.GetValue<int>()));
        Assert.Null(full.Str("coverageWarning"));
    }

    [Fact]
    public async Task Certificate_can_be_registered_with_a_validated_file_or_with_a_url()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        var url = $"/api/v1/stores/{storeId}/equipment/{equipment.EquipmentId}/certificates";

        var created = await PostCertificateAsync(url, manager.Token, "CERT-001", PdfBytes, "certificate.pdf", "application/pdf",
            HttpStatusCode.Created);
        var fileUrl = created.Str("documentFileUrl");
        Assert.StartsWith("https://", fileUrl);
        Assert.Contains($"stores/{storeId}/certificates/{equipment.EquipmentId}", fileUrl);
        Assert.EndsWith(".pdf", fileUrl);
        await PostCertificateAsync(url, manager.Token, "CERT-002", PngBytes, "scan.png", "image/png", HttpStatusCode.Created);

        // Rejected before anything is stored: wrong content, mismatched MIME type, missing file, too large, duplicate number.
        var fake = await PostCertificateAsync(url, manager.Token, "CERT-003", Encoding.ASCII.GetBytes("just text"), "fake.pdf", "application/pdf",
            HttpStatusCode.BadRequest);
        Assert.Equal("UNSUPPORTED_FORMAT", fake["errors"]!["file"]![0]!.GetValue<string>());
        await PostCertificateAsync(url, manager.Token, "CERT-004", PdfBytes, "certificate.pdf", "image/png", HttpStatusCode.BadRequest);
        var missing = await PostCertificateAsync(url, manager.Token, "CERT-005", null, null, null, HttpStatusCode.BadRequest);
        Assert.Equal("REQUIRED", missing["errors"]!["file"]![0]!.GetValue<string>());
        var big = new byte[10 * 1024 * 1024 + 1];
        PdfBytes.CopyTo(big, 0);
        await PostCertificateAsync(url, manager.Token, "CERT-006", big, "big.pdf", "application/pdf", HttpStatusCode.RequestEntityTooLarge);
        await PostCertificateAsync(url, manager.Token, "CERT-001", PdfBytes, "again.pdf", "application/pdf", HttpStatusCode.Conflict);

        // URL-only registration keeps working.
        await SendJsonAsync(_client, HttpMethod.Post, url, manager.Token, new
        {
            technicianName = "Luis Rojas", certificationNumber = "CERT-URL", issuedAt = DateTimeOffset.UtcNow.AddDays(-1),
            expiresAt = DateTimeOffset.UtcNow.AddYears(1), documentFileUrl = "https://files.example.com/cert-url.pdf"
        }, HttpStatusCode.Created);

        var list = await GetJsonAsync(_client, url, manager.Token);
        Assert.Equal(3L, list["totalItems"]!.GetValue<long>());
        Assert.Contains(list["items"]!.AsArray(), c => c!.AsObject().Str("documentFileUrl") == fileUrl);
    }

    [Fact]
    public async Task Energy_and_safety_reports_are_queued_processed_and_downloadable_when_completed()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddMinutes(-2), 0f);
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddMinutes(-1), 0f);

        using var energyRequest = Authorized(HttpMethod.Post, $"/api/v1/stores/{storeId}/analytics/report-jobs", manager.Token, new
        {
            from = DateTime.UtcNow.AddDays(-1).ToString("O"), to = DateTime.UtcNow.ToString("O"), format = "csv"
        });
        using var energyResponse = await _client.SendAsync(energyRequest);
        var queued = await ReadJsonAsync(energyResponse, HttpStatusCode.Accepted);
        Assert.Equal(("ENERGY", "csv"), (queued.Str("kind"), queued.Str("format")));
        Assert.Contains(queued.Str("status"), new[] { "QUEUED", "PROCESSING", "COMPLETED" });
        Assert.StartsWith("rjob-", queued.Str("jobId"));
        Assert.Equal(queued.Str("statusUrl"), energyResponse.Headers.Location?.OriginalString);

        var energy = await CompletedAsync(manager.Token, queued.Str("statusUrl")!);
        Assert.NotNull(energy.Str("reportId"));
        using (var download = Authorized(HttpMethod.Get, energy.Str("downloadUrl")!, manager.Token))
        using (var file = await _client.SendAsync(download))
        {
            Assert.Equal(HttpStatusCode.OK, file.StatusCode);
            Assert.Equal("text/csv", file.Content.Headers.ContentType?.MediaType);
        }

        var ohsQueued = await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/compliance/report-jobs", manager.Token,
            new { }, HttpStatusCode.Accepted);
        Assert.Equal(("OHS", "pdf"), (ohsQueued.Str("kind"), ohsQueued.Str("format")));
        var ohs = await CompletedAsync(manager.Token, ohsQueued.Str("statusUrl")!);
        Assert.EndsWith("/download", ohs.Str("downloadUrl"));
        using (var download = Authorized(HttpMethod.Get, ohs.Str("downloadUrl")!, manager.Token))
        using (var file = await _client.SendAsync(download))
        {
            Assert.Equal(HttpStatusCode.OK, file.StatusCode);
            Assert.Equal("application/pdf", file.Content.Headers.ContentType?.MediaType);
        }

        var jobs = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/report-jobs?status=COMPLETED", manager.Token);
        Assert.Equal(2L, jobs["totalItems"]!.GetValue<long>());
        var energyOnly = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/report-jobs?kind=ENERGY", manager.Token);
        Assert.Equal("ENERGY", Assert.Single(energyOnly["items"]!.AsArray())!.AsObject().Str("kind"));
    }

    [Fact]
    public async Task Report_jobs_validate_the_request_and_are_scoped_to_the_store()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var (other, _, otherStore) = await ManagerWithWorkerAsync(_client);
        var period = new { from = DateTime.UtcNow.AddDays(-1).ToString("O"), to = DateTime.UtcNow.ToString("O"), format = "docx" };
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/analytics/report-jobs", manager.Token, period,
            HttpStatusCode.BadRequest);
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/analytics/report-jobs", manager.Token,
            new { from = DateTime.UtcNow.AddDays(-40).ToString("O"), to = DateTime.UtcNow.ToString("O"), format = "pdf" }, HttpStatusCode.BadRequest);
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{otherStore}/compliance/report-jobs", manager.Token, new { },
            HttpStatusCode.NotFound);

        var job = await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{otherStore}/compliance/report-jobs", other.Token, new { },
            HttpStatusCode.Accepted);
        await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/report-jobs/{job.Str("jobId")}", manager.Token, HttpStatusCode.NotFound);
        await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/report-jobs/rjob-missing", manager.Token, HttpStatusCode.NotFound);
        await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/report-jobs?kind=OTHER", manager.Token, HttpStatusCode.BadRequest);
    }

    private async Task<JsonObject> CompletedAsync(string token, string statusUrl)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            var job = await GetJsonAsync(_client, statusUrl, token);
            var status = job.Str("status");
            Assert.NotEqual("FAILED", status);
            if (status == "COMPLETED") return job;
            Assert.True(DateTime.UtcNow < deadline, $"The job is still {status}: {job.ToJsonString()}");
            await Task.Delay(200);
        }
    }

    private async Task<JsonObject> PostCertificateAsync(string url, string token, string number, byte[]? content, string? fileName,
        string? contentType, HttpStatusCode expected)
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent("Luis Rojas"), "technicianName" },
            { new StringContent(number), "certificationNumber" },
            { new StringContent("Insulation test and breaker replacement"), "workDescription" },
            { new StringContent(DateTimeOffset.UtcNow.AddDays(-1).ToString("O")), "issuedAt" },
            { new StringContent(DateTimeOffset.UtcNow.AddYears(1).ToString("O")), "expiresAt" },
        };
        if (content != null)
        {
            var file = new ByteArrayContent(content);
            file.Headers.ContentType = new MediaTypeHeaderValue(contentType!);
            form.Add(file, "file", fileName!);
        }
        using var request = Authorized(HttpMethod.Post, url, token);
        request.Content = form;
        using var response = await _client.SendAsync(request);
        return await ReadJsonAsync(response, expected);
    }
}
