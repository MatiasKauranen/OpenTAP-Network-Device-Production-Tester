using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using OpenTap;
using ProductionTester.Resources;

namespace ProductionTester.Steps;

public sealed record Measurement(string Value, string Unit, double? Lower, double? Upper, string Expected, bool Passed);

public abstract class ProductionStep : TestStep
{
    [Display("Device", "Network device tested by this step.", "Resources", 0)]
    public SimulatedNetworkDevice Device { get; set; } = null!;

    protected ProductionStep()
    {
        Rules.Add(() => Device != null, "Select a network DUT.", nameof(Device));
    }

    protected abstract Measurement Measure();
    protected virtual Measurement ErrorMeasurement => new("", "", null, null, "", false);

    public sealed override void Run()
    {
        var timer = Stopwatch.StartNew();
        try
        {
            TapThread.ThrowIfAborted();
            var measurement = Measure();
            var verdict = measurement.Passed ? Verdict.Pass : Verdict.Fail;
            UpgradeVerdict(verdict);
            Publish(measurement, verdict, timer.Elapsed.TotalSeconds, "");
        }
        catch (OperationCanceledException)
        {
            UpgradeVerdict(Verdict.Aborted);
            Publish(ErrorMeasurement, Verdict.Aborted, timer.Elapsed.TotalSeconds, "Execution interrupted.");
            throw;
        }
        catch (Exception exception)
        {
            UpgradeVerdict(Verdict.Error);
            Publish(ErrorMeasurement, Verdict.Error, timer.Elapsed.TotalSeconds, exception.ToString());
            throw; // OpenTAP records the exception and applies native break conditions.
        }
    }

    private void Publish(Measurement measurement, Verdict verdict, double duration, string error)
    {
        Results.Publish("Production Measurement", new List<string>
        {
            "SerialNumber", "TimestampUtc", "MeasuredValue", "Unit", "LowerLimit", "UpperLimit",
            "ExpectedValue", "Verdict", "ExecutionDurationSeconds", "ErrorDetails"
        }, Device?.SerialNumber ?? "", DateTimeOffset.UtcNow.ToString("O"), measurement.Value,
            measurement.Unit, measurement.Lower ?? double.NaN, measurement.Upper ?? double.NaN,
            measurement.Expected, verdict.ToString(), duration, error);
    }

    public override void PostPlanRun()
    {
        // Also protects plans that an API caller deliberately leaves open between runs.
        try { Device?.PowerOff(); }
        finally { base.PostPlanRun(); }
    }

    protected static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
