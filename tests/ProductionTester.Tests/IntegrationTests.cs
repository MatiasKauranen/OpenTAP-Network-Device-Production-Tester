using System.Text.Json;
using OpenTap;
using ProductionTester.Demo;
using ProductionTester.Reporting;
using ProductionTester.Resources;
using ProductionTester.Simulation;
using ProductionTester.Steps;
using Xunit;

namespace ProductionTester.Tests;

public sealed class IntegrationTests
{
    public static IEnumerable<object[]> DemoCases => ProductionPlans.Cases.Select(demo => new object[] { demo.Name });

    [Theory]
    [MemberData(nameof(DemoCases))]
    public void SavedPlansExecuteWithExpectedVerdictsResultsAndCleanup(string name)
    {
        var demo = ProductionPlans.Cases.Single(item => item.Name == name);
        var bench = CreateBench(demo);
        string path = Path.Combine(AppContext.BaseDirectory, "TestPlans", name + ".TapPlan");
        var plan = TestPlan.Load(path); // Executes the checked-in XML, including native break conditions.
        var run = plan.Execute(new[] { bench.Listener });
        Assert.Equal(demo.ExpectedVerdict, run.Verdict);
        AssertSafe(bench);
        Assert.Null(bench.Listener.LastWriteError);
        var report = Assert.IsType<ProductionReport>(bench.Listener.LastReport);
        Assert.Equal(run.Id, report.TestRunId);
        Assert.Equal(run.Verdict.ToString(), report.FinalVerdict);
        Assert.True(report.TotalExecutionDurationSeconds >= 0);
        int expectedRows = name switch { "ConnectionError" => 0, "MeasurementError" => 3, "CurrentFailureCritical" => 4, "MultipleDevices" => 24, _ => 8 };
        Assert.Equal(expectedRows, report.Results.Count);
        Assert.All(report.Results, result =>
        {
            Assert.NotEmpty(result.SerialNumber);
            Assert.NotEmpty(result.TestStepName);
            Assert.Equal(run.Id, result.TestRunId);
            Assert.True(result.ExecutionDurationSeconds >= 0);
        });
        if (demo.ExpectedVerdict == Verdict.Error) Assert.NotEmpty(report.ErrorDetails);
        if (name == "VoltageFailure")
        {
            Assert.Equal("Fail", report.Results.Single(result => result.TestStepName == "Voltage Test").Verdict);
            Assert.Equal("Pass", report.Results.Last().Verdict); // Later Pass must preserve final Fail.
        }
        if (name == "CurrentFailureCritical" || name == "MeasurementError")
            Assert.DoesNotContain(report.Results, result => result.TestStepName == "Power Off");
        if (name == "MultipleDevices") Assert.Equal(3, report.Results.Select(result => result.SerialNumber).Distinct().Count());
        var onDisk = JsonSerializer.Deserialize<ProductionReport>(File.ReadAllText(bench.Listener.LastJsonPath!))!;
        Assert.Equal(report.TestRunId, onDisk.TestRunId);
        Assert.Equal(expectedRows, onDisk.Results.Count);
        Assert.Equal(expectedRows + 1, File.ReadAllText(bench.Listener.LastCsvPath!).Split("\"Measurement\"").Length);
        Assert.Contains("\"Summary\"", File.ReadAllText(bench.Listener.LastCsvPath!));
    }

    [Fact]
    public void ErrorCannotBeOverwrittenByLaterPassWhenExecutionContinues()
    {
        var bench = CreateBench(ProductionPlans.Cases.Single(demo => demo.Name == "MeasurementError"));
        BreakConditionProperty.SetBreakCondition(bench.Plan, 0);
        var run = bench.Plan.Execute(new[] { bench.Listener });
        Assert.Equal(Verdict.Error, run.Verdict);
        Assert.Equal(8, bench.Listener.LastReport!.Results.Count);
        Assert.Equal("Pass", bench.Listener.LastReport.Results.Last().Verdict);
        AssertSafe(bench);
    }

    [Fact]
    public void CleanupDoesNotDependOnExplicitPowerOffStep()
    {
        var bench = CreateBench(ProductionPlans.Cases[0]);
        bench.Plan.ChildTestSteps.RemoveAt(7);
        Assert.Equal(Verdict.Pass, bench.Plan.Execute(new[] { bench.Listener }).Verdict);
        AssertSafe(bench);
    }

    [Fact]
    public void PostPlanRunPowersOffEvenWhenCallerKeepsPlanOpen()
    {
        var bench = CreateBench(ProductionPlans.Cases[0]);
        bench.Plan.ChildTestSteps.RemoveAt(7);
        bench.Plan.Open(new[] { bench.Listener });
        try
        {
            Assert.Equal(Verdict.Pass, bench.Plan.Execute(new[] { bench.Listener }).Verdict);
            Assert.True(bench.Devices[0].IsConnected);
            Assert.False(bench.Devices[0].PowerState);
        }
        finally { bench.Plan.Close(); }
        AssertSafe(bench);
    }

    [Fact]
    public async Task CancellationWhilePoweredClosesResources()
    {
        var bench = CreateBench(ProductionPlans.Cases[0]);
        using var entered = new ManualResetEventSlim();
        bench.Plan.ChildTestSteps.Insert(2, new WaitForCancellationStep(entered));
        using var cancellation = new CancellationTokenSource();
        var execution = bench.Plan.ExecuteAsync(new[] { bench.Listener }, null, null, cancellation.Token);
        try
        {
            Assert.True(await Task.Run(() => entered.Wait(TimeSpan.FromSeconds(15))));
            Assert.True(bench.Devices[0].PowerState);
        }
        finally { cancellation.Cancel(); }
        var run = await execution.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(Verdict.Aborted, run.Verdict);
        Assert.DoesNotContain(bench.Listener.LastReport!.Results, row => row.TestStepName == "Power Off");
        AssertSafe(bench);
    }

    [Fact]
    public void RepeatedRunsUseDifferentFilesAndRunIds()
    {
        var bench = CreateBench(ProductionPlans.Cases[0]);
        var first = bench.Plan.Execute(new[] { bench.Listener });
        string firstPath = bench.Listener.LastJsonPath!;
        string firstContent = File.ReadAllText(firstPath);
        var second = bench.Plan.Execute(new[] { bench.Listener });
        Assert.NotEqual(first.Id, second.Id);
        Assert.NotEqual(firstPath, bench.Listener.LastJsonPath);
        Assert.Equal(firstContent, File.ReadAllText(firstPath));
        Assert.Equal(8, bench.Listener.LastReport!.Results.Count);
        AssertSafe(bench);
    }

    [Theory]
    [InlineData(4.75)]
    [InlineData(5.25)]
    public void VoltageBoundaryValuesPassInRealPlan(double voltage)
    {
        var bench = CreateBench(ProductionPlans.Cases[0]);
        bench.Plan.ChildTestSteps.OfType<PowerOnStep>().Single().SupplyVoltage = voltage;
        Assert.Equal(Verdict.Pass, bench.Plan.Execute(new[] { bench.Listener }).Verdict);
        var row = bench.Listener.LastReport!.Results.Single(result => result.TestStepName == "Voltage Test");
        Assert.Equal(4.75, row.LowerLimit);
        Assert.Equal(5.25, row.UpperLimit);
        Assert.Equal("V", row.Unit);
        AssertSafe(bench);
    }

    [Fact]
    public void ChangedFirmwareAndMeasurementLimitsAreHonoredAfterSerialization()
    {
        var demo = ProductionPlans.Cases.Single(item => item.Name == "FirmwareFailure");
        var bench = CreateBench(demo);
        bench.Plan.ChildTestSteps.OfType<FirmwareVersionTestStep>().Single().ExpectedVersion = "0.9.0";
        bench.Plan.ChildTestSteps.OfType<TemperatureTestStep>().Single().LowerLimit = 35;
        bench.Plan.ChildTestSteps.OfType<TemperatureTestStep>().Single().UpperLimit = 35;
        bench.Plan.ChildTestSteps.OfType<CommunicationTestStep>().Single().MaximumPacketLoss = 0.1;
        string path = Path.Combine(Path.GetDirectoryName(bench.Listener.OutputDirectory)!, "modified.TapPlan");
        bench.Plan.Save(path);
        Assert.Equal(Verdict.Pass, TestPlan.Load(path).Execute(new[] { bench.Listener }).Verdict);
        AssertSafe(bench);
    }

    [Fact]
    public void ResultDestinationFailureProducesErrorAndSafeDevice()
    {
        var bench = CreateBench(ProductionPlans.Cases[0]);
        string file = Path.Combine(Path.GetDirectoryName(bench.Listener.OutputDirectory)!, "existing-file");
        File.WriteAllText(file, "Cannot be a directory");
        bench.Listener.OutputDirectory = file;
        Assert.Equal(Verdict.Error, bench.Plan.Execute(new[] { bench.Listener }).Verdict);
        AssertSafe(bench);
    }

    [Fact]
    public void PluginsAreDiscoveredByOpenTap()
    {
        Assert.Contains(typeof(VoltageTestStep), PluginManager.GetPlugins(typeof(ITestStep)));
        Assert.Contains(typeof(SimulatedMultimeter), PluginManager.GetPlugins(typeof(IInstrument)));
        Assert.Contains(typeof(SimulatedNetworkDevice), PluginManager.GetPlugins(typeof(IDut)));
        Assert.Contains(typeof(ProductionResultListener), PluginManager.GetPlugins(typeof(IResultListener)));
    }

    private static ProductionBench CreateBench(DemoCase demo)
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "TestResults", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        ComponentSettings.SettingsDirectoryRoot = Path.Combine(directory, "Settings");
        ComponentSettings.PersistSettingGroups = false;
        return ProductionPlans.Create(demo, Path.Combine(directory, "Results"));
    }

    private static void AssertSafe(ProductionBench bench)
    {
        Assert.All(bench.Devices, device => { Assert.False(device.PowerState); Assert.False(device.IsConnected); });
        Assert.False(bench.Supply.IsConnected);
        Assert.False(bench.Meter.IsConnected);
        Assert.False(bench.Sensor.IsConnected);
        Assert.False(bench.Analyzer.IsConnected);
        Assert.False(bench.Listener.IsConnected);
    }
}

public sealed class WaitForCancellationStep : TestStep
{
    private readonly ManualResetEventSlim entered;
    public WaitForCancellationStep(ManualResetEventSlim entered) { this.entered = entered; }
    public override void Run()
    {
        entered.Set();
        if (!TapThread.Current.AbortToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(15)))
            throw new TimeoutException("The integration test did not cancel execution.");
        TapThread.ThrowIfAborted();
    }
}
