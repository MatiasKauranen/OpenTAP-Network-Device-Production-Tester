using System.ComponentModel;
using System.Globalization;
using System.Xml.Serialization;
using OpenTap;

namespace ProductionTester.Reporting;

[Display("Production Results", "Writes one CSV, JSON report and engine log per run.", "Production Tester")]
public sealed class ProductionResultListener : ResultListener
{
    private readonly object gate = new();
    private readonly List<ProductionResult> rows = new();
    private readonly Dictionary<Guid, TestStepRun> steps = new();
    private Guid runId;
    private string runDirectory = "";

    [Display("Output directory", "Relative paths are resolved from the process working directory.", "Files")]
    [DirectoryPath]
    public string OutputDirectory { get; set; } = "Results";

    [Browsable(false), XmlIgnore] public ProductionReport? LastReport { get; private set; }
    [Browsable(false), XmlIgnore] public string? LastJsonPath { get; private set; }
    [Browsable(false), XmlIgnore] public string? LastCsvPath { get; private set; }
    [Browsable(false), XmlIgnore] public Exception? LastWriteError { get; private set; }

    public ProductionResultListener()
    {
        Name = "Production Results";
        Rules.Add(() => !string.IsNullOrWhiteSpace(OutputDirectory), "Output directory is required.", nameof(OutputDirectory));
    }

    public override void Open()
    {
        // Fail before powering the DUT if the destination cannot be used.
        Directory.CreateDirectory(Path.GetFullPath(OutputDirectory));
        string probe = Path.Combine(OutputDirectory, $".write-probe-{Guid.NewGuid():N}");
        using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write)) { }
        File.Delete(probe);
        base.Open();
    }

    public override void OnTestPlanRunStart(TestPlanRun planRun)
    {
        lock (gate)
        {
            rows.Clear(); steps.Clear();
            LastReport = null; LastJsonPath = null; LastCsvPath = null; LastWriteError = null;
            runId = planRun.Id;
            runDirectory = Path.Combine(Path.GetFullPath(OutputDirectory), $"{planRun.StartTime.ToUniversalTime():yyyyMMddTHHmmssfffZ}-{runId:N}");
            Directory.CreateDirectory(runDirectory);
        }
    }

    public override void OnTestStepRunStart(TestStepRun stepRun)
    {
        lock (gate) steps[stepRun.Id] = stepRun;
    }

    public override void OnTestStepRunCompleted(TestStepRun stepRun)
    {
        lock (gate) steps[stepRun.Id] = stepRun;
    }

    public override void OnResultPublished(Guid stepRunId, ResultTable result)
    {
        if (result.Name != "Production Measurement") return;
        lock (gate)
        {
            for (int i = 0; i < result.Rows; i++)
            {
                object? Get(string name) => result.Columns.First(column => column.Name == name).Data.GetValue(i);
                string Text(string name) => Convert.ToString(Get(name), CultureInfo.InvariantCulture) ?? "";
                double? Limit(string name) => Get(name) is double value && double.IsFinite(value) ? value : null;
                rows.Add(new ProductionResult
                {
                    TestRunId = runId, StepRunId = stepRunId, SerialNumber = Text("SerialNumber"),
                    TimestampUtc = DateTimeOffset.Parse(Text("TimestampUtc"), CultureInfo.InvariantCulture),
                    MeasuredValue = Text("MeasuredValue"), Unit = Text("Unit"),
                    LowerLimit = Limit("LowerLimit"), UpperLimit = Limit("UpperLimit"),
                    ExpectedValue = Text("ExpectedValue"), Verdict = Text("Verdict"),
                    ExecutionDurationSeconds = Convert.ToDouble(Get("ExecutionDurationSeconds"), CultureInfo.InvariantCulture),
                    ErrorDetails = Text("ErrorDetails")
                });
            }
        }
    }

    public override void OnTestPlanRunCompleted(TestPlanRun planRun, Stream logStream)
    {
        lock (gate)
        {
            try
            {
                using var logReader = new StreamReader(logStream, leaveOpen: true);
                string engineLog = logReader.ReadToEnd();
                // OpenTAP can deliver a result after step completion. Reconcile only here,
                // when all result tables and final step verdicts are available.
                var completed = rows.Select(row => steps.TryGetValue(row.StepRunId, out var step)
                    ? row with
                    {
                        TestStepName = step.TestStepName, Verdict = step.Verdict.ToString(),
                        ExecutionDurationSeconds = step.Duration.TotalSeconds,
                        ErrorDetails = string.IsNullOrEmpty(row.ErrorDetails) ? step.Exception?.ToString() ?? "" : row.ErrorDetails
                    } : row).ToList();
                foreach (var step in steps.Values.Where(step => !rows.Any(row => row.StepRunId == step.Id)))
                    completed.Add(new ProductionResult
                    {
                        TestRunId = runId, StepRunId = step.Id, TestStepName = step.TestStepName,
                        TimestampUtc = new DateTimeOffset(step.StartTime.ToUniversalTime()),
                        Verdict = step.Verdict.ToString(), ExecutionDurationSeconds = step.Duration.TotalSeconds,
                        ErrorDetails = step.Exception?.ToString() ?? ""
                    });
                string errors = planRun.Exception?.ToString() ?? string.Join(Environment.NewLine,
                    completed.Select(row => row.ErrorDetails).Where(error => error.Length > 0).Distinct());
                if (string.IsNullOrEmpty(errors) && planRun.Verdict == Verdict.Error)
                    errors = string.Join(Environment.NewLine, engineLog.Split('\n')
                        .Where(line => line.Contains("; Error", StringComparison.Ordinal)));
                LastReport = new ProductionReport
                {
                    TestRunId = runId, TimestampUtc = new DateTimeOffset(planRun.StartTime.ToUniversalTime()),
                    FinalVerdict = planRun.Verdict.ToString(), TotalExecutionDurationSeconds = planRun.Duration.TotalSeconds,
                    ErrorDetails = errors,
                    Results = completed
                };
                string jsonPath = Path.Combine(runDirectory, "results.json");
                string csvPath = Path.Combine(runDirectory, "results.csv");
                ReportSerializer.WriteNew(jsonPath, ReportSerializer.Json(LastReport));
                ReportSerializer.WriteNew(csvPath, ReportSerializer.Csv(LastReport));
                ReportSerializer.WriteNew(Path.Combine(runDirectory, "engine.log"), engineLog);
                LastJsonPath = jsonPath; LastCsvPath = csvPath;
                planRun.PublishArtifact(jsonPath);
                planRun.PublishArtifact(csvPath);
                Log.Info("Production reports: {0}", runDirectory);
            }
            catch (Exception exception)
            {
                LastWriteError = exception;
                planRun.UpgradeVerdict(Verdict.Error);
                Log.Error("Production report export failed: {0}", exception.Message);
                throw;
            }
        }
    }
}
