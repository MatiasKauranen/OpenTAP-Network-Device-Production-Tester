using System.Text.Json;
using ProductionTester.Reporting;
using Xunit;

namespace ProductionTester.Tests;

public sealed class ReportingTests
{
    [Fact]
    public void JsonRoundTripsMeasurementsAndSummary()
    {
        var report = Sample();
        var restored = JsonSerializer.Deserialize<ProductionReport>(ReportSerializer.Json(report))!;
        Assert.Equal(report.TestRunId, restored.TestRunId);
        Assert.Equal("Error", restored.FinalVerdict);
        Assert.Equal(1.25, restored.TotalExecutionDurationSeconds);
        Assert.Equal(report.Results.Single(), restored.Results.Single());
    }

    [Fact]
    public void CsvEscapesCommasQuotesAndNewlinesAndIncludesSummary()
    {
        var csv = ReportSerializer.Csv(Sample());
        Assert.Contains("\"NET,\"\"special\"\"\"", csv);
        Assert.Contains("\"first line\nsecond line\"", csv);
        Assert.Contains("\"Summary\"", csv);
        Assert.Contains("\"Error\",\"1.25\"", csv);
    }

    [Fact]
    public void ExistingReportsAreNeverOverwritten()
    {
        string directory = Path.Combine(Path.GetTempPath(), "production-report-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "results.json");
        try
        {
            ReportSerializer.WriteNew(path, "original");
            Assert.Throws<IOException>(() => ReportSerializer.WriteNew(path, "replacement"));
            Assert.Equal("original", File.ReadAllText(path));
        }
        finally { File.Delete(path); Directory.Delete(directory); }
    }

    private static ProductionReport Sample()
    {
        var id = Guid.NewGuid();
        return new ProductionReport
        {
            TestRunId = id, TimestampUtc = DateTimeOffset.UtcNow, FinalVerdict = "Error", TotalExecutionDurationSeconds = 1.25,
            Results = new[] { new ProductionResult
            {
                TestRunId = id, StepRunId = Guid.NewGuid(), SerialNumber = "NET,\"special\"", TimestampUtc = DateTimeOffset.UtcNow,
                TestStepName = "Voltage", MeasuredValue = "6", Unit = "V", LowerLimit = 4.75, UpperLimit = 5.25,
                Verdict = "Error", ExecutionDurationSeconds = 0.25, ErrorDetails = "first line\nsecond line"
            } }
        };
    }
}
