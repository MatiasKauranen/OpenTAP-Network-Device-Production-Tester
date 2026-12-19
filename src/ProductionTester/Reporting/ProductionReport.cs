using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ProductionTester.Reporting;

public sealed record ProductionResult
{
    public Guid TestRunId { get; init; }
    public Guid StepRunId { get; init; }
    public string SerialNumber { get; init; } = "";
    public DateTimeOffset TimestampUtc { get; init; }
    public string TestStepName { get; init; } = "";
    public string MeasuredValue { get; init; } = "";
    public string Unit { get; init; } = "";
    public double? LowerLimit { get; init; }
    public double? UpperLimit { get; init; }
    public string ExpectedValue { get; init; } = "";
    public string Verdict { get; init; } = "NotSet";
    public double ExecutionDurationSeconds { get; init; }
    public string ErrorDetails { get; init; } = "";
}

public sealed record ProductionReport
{
    public Guid TestRunId { get; init; }
    public DateTimeOffset TimestampUtc { get; init; }
    public string FinalVerdict { get; init; } = "NotSet";
    public double TotalExecutionDurationSeconds { get; init; }
    public string ErrorDetails { get; init; } = "";
    public IReadOnlyList<ProductionResult> Results { get; init; } = Array.Empty<ProductionResult>();
}

public static class ReportSerializer
{
    public static string Json(ProductionReport report) => JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });

    public static string Csv(ProductionReport report)
    {
        var output = new StringBuilder();
        output.AppendLine("RecordType,TestRunId,StepRunId,SerialNumber,TimestampUtc,TestStepName,MeasuredValue,Unit,LowerLimit,UpperLimit,ExpectedValue,Verdict,ExecutionDurationSeconds,ErrorDetails");
        foreach (var row in report.Results)
            Append(output, "Measurement", row.TestRunId, row.StepRunId, row.SerialNumber, row.TimestampUtc.ToString("O"),
                row.TestStepName, row.MeasuredValue, row.Unit, row.LowerLimit, row.UpperLimit, row.ExpectedValue,
                row.Verdict, row.ExecutionDurationSeconds, row.ErrorDetails);
        Append(output, "Summary", report.TestRunId, "", "", report.TimestampUtc.ToString("O"), "Test run summary",
            "", "", null, null, "", report.FinalVerdict, report.TotalExecutionDurationSeconds, report.ErrorDetails);
        return output.ToString();
    }

    private static void Append(StringBuilder output, params object?[] values) => output.AppendLine(string.Join(",",
        values.Select(value => "\"" + (Convert.ToString(value, CultureInfo.InvariantCulture) ?? "").Replace("\"", "\"\"") + "\"")));

    public static void WriteNew(string path, string content)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        writer.Write(content);
    }
}
