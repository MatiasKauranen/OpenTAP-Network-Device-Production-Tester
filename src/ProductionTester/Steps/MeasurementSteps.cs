using OpenTap;
using ProductionTester.Resources;
using ProductionTester.Simulation;

namespace ProductionTester.Steps;

public abstract class RangeMeasurementStep : ProductionStep
{
    [Display("Lower limit", "Inclusive minimum accepted measurement.", "Limits", 1)]
    public virtual double LowerLimit { get; set; }
    [Display("Upper limit", "Inclusive maximum accepted measurement.", "Limits", 2)]
    public virtual double UpperLimit { get; set; }
    protected abstract string MeasurementUnit { get; }
    protected abstract double ReadValue();

    protected RangeMeasurementStep()
    {
        Rules.Add(() => Acceptance.ValidLimits(LowerLimit, UpperLimit),
            "Limits must be finite and lower must not exceed upper.", nameof(LowerLimit), nameof(UpperLimit));
    }

    protected override Measurement Measure()
    {
        double value = ReadValue();
        return new(Number(value), MeasurementUnit, LowerLimit, UpperLimit, "", Acceptance.Within(value, LowerLimit, UpperLimit));
    }
    protected override Measurement ErrorMeasurement => new("", MeasurementUnit, LowerLimit, UpperLimit, "", false);
}

[Display("Voltage Test", "Checks measured voltage against inclusive limits.", "Production Tester")]
public sealed class VoltageTestStep : RangeMeasurementStep
{
    [Display("Multimeter", "Connected voltage measurement instrument.", "Resources")]
    public SimulatedMultimeter Multimeter { get; set; } = null!;
    [Unit("V")] public override double LowerLimit { get; set; } = 4.75;
    [Unit("V")] public override double UpperLimit { get; set; } = 5.25;
    protected override string MeasurementUnit => "V";
    protected override double ReadValue() => Multimeter.MeasureVoltage(Device);
    public VoltageTestStep()
    {
        Name = "Voltage Test";
        Rules.Add(() => Multimeter != null, "Select a multimeter.", nameof(Multimeter));
    }
}

[Display("Current Test", "Checks measured current against inclusive limits.", "Production Tester")]
public sealed class CurrentTestStep : RangeMeasurementStep
{
    [Display("Multimeter", "Connected current measurement instrument.", "Resources")]
    public SimulatedMultimeter Multimeter { get; set; } = null!;
    [Unit("mA", UseEngineeringPrefix: false)] public override double LowerLimit { get; set; } = 100;
    [Unit("mA", UseEngineeringPrefix: false)] public override double UpperLimit { get; set; } = 500;
    protected override string MeasurementUnit => "mA";
    protected override double ReadValue() => Multimeter.MeasureCurrent(Device);
    public CurrentTestStep()
    {
        Name = "Current Test";
        Rules.Add(() => Multimeter != null, "Select a multimeter.", nameof(Multimeter));
    }
}

[Display("Temperature Test", "Checks temperature against inclusive limits.", "Production Tester")]
public sealed class TemperatureTestStep : RangeMeasurementStep
{
    [Display("Temperature sensor", "Connected temperature instrument.", "Resources")]
    public SimulatedTemperatureSensor Sensor { get; set; } = null!;
    [Unit("°C", UseEngineeringPrefix: false)] public override double LowerLimit { get; set; } = 0;
    [Unit("°C", UseEngineeringPrefix: false)] public override double UpperLimit { get; set; } = 70;
    protected override string MeasurementUnit => "°C";
    protected override double ReadValue() => Sensor.MeasureTemperature(Device);
    public TemperatureTestStep()
    {
        Name = "Temperature Test";
        Rules.Add(() => Sensor != null, "Select a temperature sensor.", nameof(Sensor));
    }
}

[Display("Firmware Version Test", "Requires an exact, case-sensitive firmware version match.", "Production Tester")]
public sealed class FirmwareVersionTestStep : ProductionStep
{
    [Display("Expected firmware", "Exact firmware version required by production.", "Limits")]
    public string ExpectedVersion { get; set; } = "1.0.0";
    public FirmwareVersionTestStep()
    {
        Name = "Firmware Version Test";
        Rules.Add(() => !string.IsNullOrWhiteSpace(ExpectedVersion), "Expected firmware must not be empty.", nameof(ExpectedVersion));
    }
    protected override Measurement Measure()
    {
        Device.Model.RequirePowered();
        return new(Device.FirmwareVersion, "", null, null, ExpectedVersion,
            Acceptance.FirmwareMatches(Device.FirmwareVersion, ExpectedVersion));
    }
    protected override Measurement ErrorMeasurement => new("", "", null, null, ExpectedVersion, false);
}

[Display("Communication Test", "Checks link status and maximum packet loss.", "Production Tester")]
public sealed class CommunicationTestStep : ProductionStep
{
    [Display("Network analyzer", "Connected packet loss measurement instrument.", "Resources")]
    public SimulatedNetworkAnalyzer Analyzer { get; set; } = null!;
    [Display("Maximum packet loss", "Inclusive packet loss limit; link must also be up.", "Limits")]
    [Unit("%", UseEngineeringPrefix: false)]
    public double MaximumPacketLoss { get; set; } = 1;

    public CommunicationTestStep()
    {
        Name = "Communication Test";
        Rules.Add(() => Analyzer != null, "Select a network analyzer.", nameof(Analyzer));
        Rules.Add(() => double.IsFinite(MaximumPacketLoss) && MaximumPacketLoss >= 0 && MaximumPacketLoss <= 100,
            "Maximum packet loss must be between 0 and 100%.", nameof(MaximumPacketLoss));
    }
    protected override Measurement Measure()
    {
        var value = Analyzer.MeasureCommunication(Device);
        return new(Number(value.PacketLossPercent), "%", 0, MaximumPacketLoss, "Link up",
            Acceptance.CommunicationPasses(value.Connected, value.PacketLossPercent, MaximumPacketLoss));
    }
    protected override Measurement ErrorMeasurement => new("", "%", 0, MaximumPacketLoss, "Link up", false);
}
