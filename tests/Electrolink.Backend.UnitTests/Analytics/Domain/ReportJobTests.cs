using Hampcoders.Electrolink.API.Analytics.Domain.Model.Aggregates;

namespace Electrolink.Backend.UnitTests.Analytics.Domain;

public class ReportJobTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

    private static ReportJob Job() => ReportJob.Queue(ReportJobKind.Energy, "store-1", "us-1", "csv", Now.AddDays(-1), Now, Now);

    [Fact]
    public void Queue_WithValidRequest_StartsQueuedAndDueNow()
    {
        // Act
        var job = Job();

        // Assert
        Assert.Equal((ReportJobStatus.Queued, 0, Now), (job.Status, job.Attempts, job.NextAttemptAtUtc));
        Assert.StartsWith("rjob-", job.Id);
    }

    [Fact]
    public void Fail_WithTransientErrorBeforeLastAttempt_RequeuesWithDelay()
    {
        // Arrange
        var job = Job();

        // Act
        job.Fail("timeout", permanent: false, Now);

        // Assert
        Assert.Equal((ReportJobStatus.Queued, Now + ReportJob.RetryDelay, "timeout"), (job.Status, job.NextAttemptAtUtc, job.LastError));
        Assert.Null(job.CompletedAtUtc);
    }

    [Fact]
    public void Fail_WithPermanentError_IsFinal()
    {
        // Arrange
        var job = Job();

        // Act
        job.Fail("bad period", permanent: true, Now);

        // Assert
        Assert.Equal((ReportJobStatus.Failed, Now), (job.Status, job.CompletedAtUtc));
    }

    [Fact]
    public void Complete_RecordsTheReportAndClearsTheError()
    {
        // Arrange
        var job = Job();
        job.Fail("timeout", permanent: false, Now);

        // Act
        job.Complete("report-1", Now.AddMinutes(1));

        // Assert
        Assert.Equal((ReportJobStatus.Completed, "report-1", (string?)null), (job.Status, job.ReportId, job.LastError));
    }

    [Fact]
    public void Queue_WithInvertedPeriod_ThrowsArgumentException()
    {
        // Act
        var act = () => ReportJob.Queue(ReportJobKind.Ohs, "store-1", "us-1", "pdf", Now, Now.AddDays(-1), Now);

        // Assert
        Assert.Throws<ArgumentException>(act);
    }
}
