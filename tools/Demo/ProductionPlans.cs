using OpenTap;
using ProductionTester.Reporting;
using ProductionTester.Resources;
using ProductionTester.Simulation;
using ProductionTester.Steps;

namespace ProductionTester.Demo;

public sealed record DemoCase(string Name, SimulationScenario Scenario, Verdict ExpectedVerdict,
    InstrumentFault MeterFault = InstrumentFault.None, bool CriticalCurrent = false, int DeviceCount = 1);

public sealed record ProductionBench(TestPlan Plan, IReadOnlyList<SimulatedNetworkDevice> Devices,
    SimulatedPowerSupply Supply, SimulatedMultimeter Meter, SimulatedTemperatureSensor Sensor,
    SimulatedNetworkAnalyzer Analyzer, ProductionResultListener Listener);

/// <summary>Creates native OpenTAP plans; all execution is delegated to TestPlan.Execute.</summary>
public static class ProductionPlans
{
    public static IReadOnlyList<DemoCase> Cases { get; } = new[]
    {
        new DemoCase("Healthy", SimulationScenario.Healthy, Verdict.Pass),
        new DemoCase("VoltageFailure", SimulationScenario.VoltageOutsideLimits, Verdict.Fail),
        new DemoCase("CurrentFailureCritical", SimulationScenario.ExcessiveCurrent, Verdict.Fail, CriticalCurrent: true),
        new DemoCase("FirmwareFailure", SimulationScenario.IncorrectFirmware, Verdict.Fail),
        new DemoCase("TemperatureFailure", SimulationScenario.ExcessiveTemperature, Verdict.Fail),
        new DemoCase("CommunicationFailure", SimulationScenario.CommunicationFailure, Verdict.Fail),
        new DemoCase("MeasurementError", SimulationScenario.Healthy, Verdict.Error, InstrumentFault.MeasurementError),
        new DemoCase("ConnectionError", SimulationScenario.Healthy, Verdict.Error, InstrumentFault.ConnectionError),
        new DemoCase("MultipleDevices", SimulationScenario.Healthy, Verdict.Pass, DeviceCount: 3)
    };

    public static ProductionBench Create(DemoCase demo, string outputDirectory)
    {
        var plan = new TestPlan();
        BreakConditionProperty.SetBreakCondition(plan, BreakCondition.BreakOnError);
        var supply = new SimulatedPowerSupply();
        var meter = new SimulatedMultimeter { Fault = demo.MeterFault };
        var sensor = new SimulatedTemperatureSensor();
        var analyzer = new SimulatedNetworkAnalyzer();
        var listener = new ProductionResultListener { OutputDirectory = outputDirectory };
        var devices = Enumerable.Range(1, demo.DeviceCount).Select(index => new SimulatedNetworkDevice
        {
            Name = demo.DeviceCount == 1 ? "Network DUT" : $"Network DUT {index}",
            SerialNumber = $"NET-{index:0000}", Scenario = demo.Scenario
        }).ToArray();

        // Register resources before saving/loading plans: the serializer resolves them by name.
        InstrumentSettings.Current.Clear();
        foreach (var instrument in new Instrument[] { supply, meter, sensor, analyzer }) InstrumentSettings.Current.Add(instrument);
        DutSettings.Current.Clear();
        foreach (var device in devices) DutSettings.Current.Add(device);
        ResultSettings.Current.Clear();
        ResultSettings.Current.Add(listener);

        foreach (var device in devices)
        {
            ProductionStep[] sequence =
            {
                new DeviceIdentificationStep { Device = device },
                new PowerOnStep { Device = device, PowerSupply = supply },
                new VoltageTestStep { Device = device, Multimeter = meter },
                new CurrentTestStep { Device = device, Multimeter = meter },
                new FirmwareVersionTestStep { Device = device },
                new TemperatureTestStep { Device = device, Sensor = sensor },
                new CommunicationTestStep { Device = device, Analyzer = analyzer },
                new PowerOffStep { Device = device, PowerSupply = supply }
            };
            if (demo.CriticalCurrent)
                BreakConditionProperty.SetBreakCondition(sequence.OfType<CurrentTestStep>().Single(), BreakCondition.BreakOnFail | BreakCondition.BreakOnError);
            foreach (var step in sequence)
            {
                if (demo.DeviceCount > 1) step.Name = $"{device.SerialNumber}: {step.Name}";
                plan.ChildTestSteps.Add(step);
            }
        }
        return new(plan, devices, supply, meter, sensor, analyzer, listener);
    }

    public static void Generate(string repositoryRoot)
    {
        ComponentSettings.SettingsDirectoryRoot = Path.Combine(repositoryRoot, "Settings");
        ComponentSettings.PersistSettingGroups = false;
        Directory.CreateDirectory(Path.Combine(repositoryRoot, "TestPlans"));
        foreach (var demo in Cases)
        {
            ComponentSettings.SetSettingsProfile("Bench", demo.Name);
            var bench = Create(demo, "Results");
            InstrumentSettings.Current.Save();
            DutSettings.Current.Save();
            ResultSettings.Current.Save();
            bench.Plan.Save(Path.Combine(repositoryRoot, "TestPlans", demo.Name + ".TapPlan"));
        }
    }
}
