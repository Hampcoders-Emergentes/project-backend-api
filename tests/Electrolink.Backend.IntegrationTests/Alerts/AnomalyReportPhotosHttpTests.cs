using System.Net;
using System.Text.Json.Nodes;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using Hampcoders.Electrolink.API.AlertManagement.Application;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;
using static Electrolink.Backend.IntegrationTests.Infrastructure.TestChannels;

namespace Electrolink.Backend.IntegrationTests.Alerts;

[Collection(ApiCollection.Name)]
public sealed class AnomalyReportPhotosHttpTests(ElectroLinkApiFactory factory)
{
    private const string Reports = "/api/v1/workers/me/anomaly-reports";
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Report_identifies_itself_and_a_registered_photo_reaches_the_manager_live()
    {
        var (manager, worker, storeId, area, fryer) = await StoreWithWorkerAsync();
        var (report, _) = await ReportAsync(worker, area, fryer, "SMOKE", "Smoke from the fryer", HttpStatusCode.Created);
        var reportId = report.Str("reportId")!;
        var alert = report["alert"]!.AsObject();
        Assert.StartsWith("rep-", reportId);
        Assert.Equal(reportId, alert.Str("reportId"));
        Assert.Empty(alert["photos"]!.AsArray());
        var sequenceBefore = alert["sequence"]!.GetValue<long>();

        await using var managerHub = Hub(factory, manager.Token);
        var updates = new Recorder(managerHub, "ReceiveAlertUpdated");
        await managerHub.StartAsync();
        await managerHub.InvokeAsync("JoinStore", storeId);

        var ticket = await SendJsonAsync(_client, HttpMethod.Post, $"{Reports}/{reportId}/photos/upload-url", worker.Token, null, HttpStatusCode.OK);
        var publicId = ticket.Str("publicId")!;
        Assert.StartsWith($"electrolink/stores/{storeId}/reports/{reportId}/", publicId);
        Assert.Equal(publicId, ticket["fields"]!.AsObject().Str("public_id"));
        Assert.Equal(5L * 1024 * 1024, ticket["maxBytes"]!.GetValue<long>());
        Assert.Equal(3, ticket["remainingPhotos"]!.GetValue<int>());

        factory.Photos.Upload(publicId, "jpg", 250_000);
        var photo = await SendJsonAsync(_client, HttpMethod.Post, $"{Reports}/{reportId}/photos", worker.Token,
            new { providerId = publicId }, HttpStatusCode.Created);
        Assert.StartsWith("rph-", photo.Str("photoId"));
        Assert.Equal("jpg", photo.Str("format"));
        Assert.Equal(250_000, photo["sizeBytes"]!.GetValue<long>());
        Assert.NotNull(photo.Str("url"));
        Assert.NotNull(photo.Str("thumbnailUrl"));
        Assert.NotNull(photo["urlExpiresAtUtc"]);

        // Registering the same file again changes nothing.
        var again = await SendJsonAsync(_client, HttpMethod.Post, $"{Reports}/{reportId}/photos", worker.Token,
            new { providerId = publicId }, HttpStatusCode.OK);
        Assert.Equal(photo.Str("photoId"), again.Str("photoId"));

        var pushed = await updates.WaitFor(a => a.GetProperty("id").GetString() == alert.Str("id") && a.GetProperty("photos").GetArrayLength() == 1);
        Assert.True(pushed.GetProperty("sequence").GetInt64() > sequenceBefore);

        var changes = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts/changes?afterSequence={sequenceBefore}", manager.Token);
        var changed = changes["items"]!.AsArray().Single(a => a!.AsObject().Str("id") == alert.Str("id"))!.AsObject();
        Assert.Equal(photo.Str("photoId"), changed["photos"]!.AsArray().Single()!.AsObject().Str("photoId"));
        var active = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts/active", manager.Token);
        Assert.Single(active["items"]!.AsArray().Single(a => a!.AsObject().Str("id") == alert.Str("id"))!["photos"]!.AsArray());
    }

    [Fact]
    public async Task Retrying_a_report_with_the_same_idempotency_key_never_duplicates_it()
    {
        var (manager, worker, storeId, area, fryer) = await StoreWithWorkerAsync();
        var key = Guid.NewGuid().ToString();
        var (first, _) = await ReportAsync(worker, area, fryer, "ABNORMAL_NOISE", "Rattling fan", HttpStatusCode.Created, key);
        var reportId = first.Str("reportId")!;

        var (retry, replayed) = await ReportAsync(worker, area, fryer, "ABNORMAL_NOISE", "Rattling fan", HttpStatusCode.OK, key);
        Assert.True(replayed);
        Assert.Equal(reportId, retry.Str("reportId"));
        Assert.False(retry["attachedToExistingIncident"]!.GetValue<bool>());
        Assert.Equal(first["alert"]!.AsObject().Str("id"), retry["alert"]!.AsObject().Str("id"));
        Assert.Empty(retry["alert"]!["attachedReports"]!.AsArray());

        var (reused, _) = await ReportAsync(worker, area, fryer, "ABNORMAL_NOISE", "Something else", HttpStatusCode.UnprocessableEntity, key);
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", reused.Str("errorCode"));

        // Keys belong to the submitter: another worker's report with the same key is a new report attached to the incident.
        var other = await SecondWorkerAsync(manager, storeId);
        var (attached, _) = await ReportAsync(other, area, fryer, "ABNORMAL_NOISE", "Still rattling", HttpStatusCode.OK, key);
        var attachedId = attached.Str("reportId")!;
        Assert.NotEqual(reportId, attachedId);
        Assert.True(attached["attachedToExistingIncident"]!.GetValue<bool>());
        Assert.Equal(attachedId, attached["alert"]!["attachedReports"]!.AsArray().Single()!.AsObject().Str("reportId"));

        var (attachedRetry, attachedReplayed) = await ReportAsync(other, area, fryer, "ABNORMAL_NOISE", "Still rattling", HttpStatusCode.OK, key);
        Assert.True(attachedReplayed);
        Assert.Equal(attachedId, attachedRetry.Str("reportId"));
        Assert.True(attachedRetry["attachedToExistingIncident"]!.GetValue<bool>());
        Assert.Single(attachedRetry["alert"]!["attachedReports"]!.AsArray());

        var alertId = first["alert"]!.AsObject().Str("id")!;
        Assert.Equal(2, await factory.QueryDb(db => db.Set<ManualReportRecord>().CountAsync(r => r.AlertId == alertId)));
    }

    [Fact]
    public async Task A_photo_of_an_attached_report_stays_with_that_report_and_only_its_author_can_add_it()
    {
        var (manager, author, storeId, area, fryer) = await StoreWithWorkerAsync();
        var (opening, _) = await ReportAsync(author, area, fryer, "OVERHEATING", "Housing is very hot", HttpStatusCode.Created);
        var colleague = await SecondWorkerAsync(manager, storeId);
        var (attached, _) = await ReportAsync(colleague, area, fryer, "BURNING_SMELL", "Smells burnt", HttpStatusCode.OK);
        var attachedId = attached.Str("reportId")!;

        var providerId = await UploadAsync(colleague, attachedId);
        await SendJsonAsync(_client, HttpMethod.Post, $"{Reports}/{attachedId}/photos", colleague.Token, new { providerId }, HttpStatusCode.Created);

        var alert = (await GetJsonAsync(_client, "/api/v1/workers/me/alerts/active", author.Token))["items"]!.AsArray()
            .Single(a => a!.AsObject().Str("id") == opening["alert"]!.AsObject().Str("id"))!.AsObject();
        Assert.Empty(alert["photos"]!.AsArray());
        var attachedReport = alert["attachedReports"]!.AsArray().Single()!.AsObject();
        Assert.Equal(attachedId, attachedReport.Str("reportId"));
        Assert.Single(attachedReport["photos"]!.AsArray());

        // Only the author of a report adds photos to it; other stores do not even see it.
        var openingId = opening.Str("reportId")!;
        await SendJsonAsync(_client, HttpMethod.Post, $"{Reports}/{openingId}/photos/upload-url", colleague.Token, null, HttpStatusCode.NotFound);
        await SendJsonAsync(_client, HttpMethod.Post, $"{Reports}/{openingId}/photos", colleague.Token, new { providerId }, HttpStatusCode.NotFound);
        var (_, stranger, _, _, _) = await StoreWithWorkerAsync();
        await SendJsonAsync(_client, HttpMethod.Post, $"{Reports}/{openingId}/photos/upload-url", stranger.Token, null, HttpStatusCode.NotFound);
        var refused = await SendJsonAsync(_client, HttpMethod.Post, $"{Reports}/{attachedId}/photos", stranger.Token, new { providerId },
            HttpStatusCode.NotFound);
        Assert.Equal("RESOURCE_NOT_FOUND", refused.Str("errorCode"));
        await SendJsonAsync(_client, HttpMethod.Post, $"{Reports}/{openingId}/photos/upload-url", manager.Token, null, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Registration_only_accepts_issued_uploaded_images_within_the_limits()
    {
        var (manager, worker, storeId, area, fryer) = await StoreWithWorkerAsync();
        var oven = await CreateEquipmentAsync(_client, manager.Token, storeId, area, "Oven");
        var reportId = (await ReportAsync(worker, area, fryer, "SPARKS", "Sparks at the plug", HttpStatusCode.Created)).Body.Str("reportId")!;
        var otherReportId = (await ReportAsync(worker, area, oven, "OTHER", "Door does not close", HttpStatusCode.Created)).Body.Str("reportId")!;

        async Task<JsonObject> Register(string providerId, HttpStatusCode expected) =>
            await SendJsonAsync(_client, HttpMethod.Post, $"{Reports}/{reportId}/photos", worker.Token, new { providerId }, expected);

        // A file that was never issued for this report, even inside its folder, or issued for another report.
        var forged = $"electrolink/stores/{storeId}/reports/{reportId}/ph-forged";
        factory.Photos.Upload(forged);
        Assert.Equal("VALIDATION_FAILED", (await Register(forged, HttpStatusCode.BadRequest)).Str("errorCode"));
        var foreign = await UploadAsync(worker, otherReportId);
        await Register(foreign, HttpStatusCode.BadRequest);

        // Issued but never uploaded; wrong format; too large; provider down.
        var notUploaded = await IssueAsync(worker, reportId);
        await Register(notUploaded, HttpStatusCode.BadRequest);
        await Register(await UploadAsync(worker, reportId, "gif"), HttpStatusCode.BadRequest);
        var tooLarge = await Register(await UploadAsync(worker, reportId, "jpg", 6L * 1024 * 1024), HttpStatusCode.RequestEntityTooLarge);
        Assert.Equal("PAYLOAD_TOO_LARGE", tooLarge.Str("errorCode"));
        var pending = await UploadAsync(worker, reportId);
        factory.Photos.Failing = true;
        try { Assert.Equal("UPSTREAM_FAILURE", (await Register(pending, HttpStatusCode.BadGateway)).Str("errorCode")); }
        finally { factory.Photos.Failing = false; }

        // Three photos at most.
        var fourth = await IssueAsync(worker, reportId);
        factory.Photos.Upload(fourth);
        await Register(pending, HttpStatusCode.Created);
        await Register(await UploadAsync(worker, reportId), HttpStatusCode.Created);
        await Register(await UploadAsync(worker, reportId, "webp"), HttpStatusCode.Created);
        Assert.Equal("PHOTO_LIMIT_REACHED", (await Register(fourth, HttpStatusCode.Conflict)).Str("errorCode"));
        var limit = await SendJsonAsync(_client, HttpMethod.Post, $"{Reports}/{reportId}/photos/upload-url", worker.Token, null, HttpStatusCode.Conflict);
        Assert.Equal("PHOTO_LIMIT_REACHED", limit.Str("errorCode"));
    }

    [Fact]
    public async Task Photos_are_accepted_for_a_while_after_resolution_and_the_sweep_removes_leftovers_and_expired_photos()
    {
        var (manager, worker, _, area, fryer) = await StoreWithWorkerAsync();
        var (report, _) = await ReportAsync(worker, area, fryer, "FLICKERING_LIGHTS", "Lights flicker", HttpStatusCode.Created);
        var reportId = report.Str("reportId")!;
        var alertId = report["alert"]!.AsObject().Str("id")!;
        var kept = await UploadAsync(worker, reportId);
        await SendJsonAsync(_client, HttpMethod.Post, $"{Reports}/{reportId}/photos", worker.Token, new { providerId = kept }, HttpStatusCode.Created);
        var abandoned = await UploadAsync(worker, reportId);

        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/alerts/{alertId}/resolve", manager.Token, new { notes = "Ballast replaced" }, HttpStatusCode.OK);
        // Still within the window after resolution (offline queues).
        await SendJsonAsync(_client, HttpMethod.Post, $"{Reports}/{reportId}/photos/upload-url", worker.Token, null, HttpStatusCode.OK);

        await factory.QueryDb(db => db.Alerts.Where(a => a.Id == alertId)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.ResolvedAtUtc, (DateTime?)DateTime.UtcNow.AddDays(-400))));
        var closed = await SendJsonAsync(_client, HttpMethod.Post, $"{Reports}/{reportId}/photos/upload-url", worker.Token, null, HttpStatusCode.Conflict);
        Assert.Equal("PHOTO_WINDOW_CLOSED", closed.Str("errorCode"));

        await factory.QueryDb(db => db.Set<ReportPhotoUpload>().Where(u => u.ReportId == reportId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.IssuedAtUtc, DateTime.UtcNow.AddHours(-3))));
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<ReportPhotoMaintenance>().Run(DateTime.UtcNow, CancellationToken.None);

        Assert.False(factory.Photos.Exists(abandoned));
        Assert.False(factory.Photos.Exists(kept));
        Assert.Equal(0, await factory.QueryDb(db => db.Set<ReportPhoto>().CountAsync(p => p.ReportId == reportId)));
        Assert.Equal(0, await factory.QueryDb(db => db.Set<ReportPhotoUpload>().CountAsync(u => u.ReportId == reportId && u.RegisteredAtUtc == null)));
    }

    private async Task<(Session Manager, Session Worker, string StoreId, string Area, string Fryer)> StoreWithWorkerAsync()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var area = await CreateAreaAsync(_client, manager.Token, storeId, "Kitchen");
        var fryer = await CreateEquipmentAsync(_client, manager.Token, storeId, area, "Fryer");
        return (manager, await WorkerSignInAsync(_client, dni), storeId, area, fryer);
    }

    private async Task<Session> SecondWorkerAsync(Session manager, string storeId)
    {
        var dni = NextDni();
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/workers", manager.Token,
            new { dni, fullName = "Maria Rojas", pin = WorkerPin }, HttpStatusCode.Created);
        return await WorkerSignInAsync(_client, dni);
    }

    private async Task<(JsonObject Body, bool Replayed)> ReportAsync(Session worker, string area, string equipment, string category,
        string description, HttpStatusCode expected, string? idempotencyKey = null)
    {
        using var request = Authorized(HttpMethod.Post, Reports, worker.Token, new { areaId = area, equipmentId = equipment, category, description });
        if (idempotencyKey != null) request.Headers.Add("Idempotency-Key", idempotencyKey);
        using var response = await _client.SendAsync(request);
        var body = await ReadJsonAsync(response, expected);
        return (body, response.Headers.TryGetValues("Idempotent-Replayed", out var values) && values.Single() == "true");
    }

    private async Task<string> IssueAsync(Session worker, string reportId) =>
        (await SendJsonAsync(_client, HttpMethod.Post, $"{Reports}/{reportId}/photos/upload-url", worker.Token, null, HttpStatusCode.OK)).Str("publicId")!;

    /// <summary>Asks for a signature and uploads a file under it, as the phone does against the provider.</summary>
    private async Task<string> UploadAsync(Session worker, string reportId, string format = "jpg", long sizeBytes = 180_000)
    {
        var providerId = await IssueAsync(worker, reportId);
        factory.Photos.Upload(providerId, format, sizeBytes);
        return providerId;
    }
}
