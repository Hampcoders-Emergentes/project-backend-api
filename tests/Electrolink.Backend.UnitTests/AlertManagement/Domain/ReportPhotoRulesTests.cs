using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Electrolink.Backend.UnitTests.AlertManagement.Domain;

public class ReportPhotoRulesTests
{
    private static readonly DateTime T0 = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
    private static readonly UserId Owner = UserId.From("us-owner");

    [Fact]
    public void Every_report_of_a_manual_incident_has_its_own_id()
    {
        var alert = Alert.ReportManually("equipment-1", Owner, "OVERHEATING", "Hot housing", null, T0, "rep-opening");
        alert.AttachReport(T0.AddMinutes(1), "SMOKE", "Now smoking", null, "rep-attached");

        Assert.Equal("rep-opening", alert.ReportId);
        Assert.Equal("rep-attached", alert.AttachedReports.Single().ReportId);
    }

    [Fact]
    public void Photos_are_accepted_while_active_and_for_the_window_after_resolution()
    {
        var alert = Alert.ReportManually("equipment-1", Owner, "OTHER", "Loose cable", null, T0);
        var window = TimeSpan.FromHours(24);
        Assert.True(alert.AcceptsPhotos(T0.AddDays(10), window));

        alert.Resolve(Owner, null, T0.AddHours(1));
        Assert.True(alert.AcceptsPhotos(T0.AddHours(25), window));
        Assert.False(alert.AcceptsPhotos(T0.AddHours(25).AddSeconds(1), window));
    }

    [Fact]
    public void Content_fingerprint_ignores_case_of_category_and_surrounding_spaces_only()
    {
        var a = ManualReportRecord.Fingerprint("area-1", "eq-1", "smoke", " Smoke from the fryer ");
        Assert.Equal(a, ManualReportRecord.Fingerprint("area-1", "eq-1", "SMOKE", "Smoke from the fryer"));
        Assert.NotEqual(a, ManualReportRecord.Fingerprint("area-1", "eq-1", "SMOKE", "Smoke from the oven"));
        Assert.NotEqual(a, ManualReportRecord.Fingerprint("area-1", "eq-2", "SMOKE", "Smoke from the fryer"));
    }

    [Fact]
    public void Upload_ids_live_in_the_report_folder()
    {
        var report = ManualReportRecord.Record("rep-1", "alert-1", "store-1", "us-worker", null, "fp", T0);
        var upload = ReportPhotoUpload.Issue(report, "us-worker", T0);
        Assert.StartsWith("electrolink/stores/store-1/reports/rep-1/ph-", upload.ProviderId);
        Assert.True(ReportPhotoRules.IsAllowedFormat("JPG"));
        Assert.False(ReportPhotoRules.IsAllowedFormat("gif"));
    }
}
