using OpenTap;
using ProductionTester.Resources;

namespace ProductionTester.Steps;

[Display("Device Identification", "Publishes the device serial number before power-on.", "Production Tester")]
public sealed class DeviceIdentificationStep : ProductionStep
{
    public DeviceIdentificationStep() { Name = "Device Identification"; }
    protected override Measurement Measure() => new(Device.SerialNumber, "", null, null, "Nonempty serial number",
        !string.IsNullOrWhiteSpace(Device.SerialNumber));
}

[Display("Power On", "Enables the simulated supply for the selected DUT.", "Production Tester")]
public sealed class PowerOnStep : ProductionStep
{
    [Display("Power supply", "Supply controlling this device.", "Resources")]
    public SimulatedPowerSupply PowerSupply { get; set; } = null!;
    [Display("Supply voltage", "Voltage applied to the simulated device.", "Power")]
    [Unit("V")]
    public double SupplyVoltage { get; set; } = 5;

    public PowerOnStep()
    {
        Name = "Power On";
        Rules.Add(() => PowerSupply != null, "Select a power supply.", nameof(PowerSupply));
        Rules.Add(() => double.IsFinite(SupplyVoltage) && SupplyVoltage > 0 && SupplyVoltage <= 12,
            "Supply voltage must be above 0 and at most 12 V.", nameof(SupplyVoltage));
    }
    protected override Measurement Measure()
    {
        PowerSupply.PowerOn(Device, SupplyVoltage);
        return new(Device.PowerState.ToString(), "", null, null, "True", Device.PowerState);
    }
}

[Display("Power Off", "Disables the simulated device supply.", "Production Tester")]
public sealed class PowerOffStep : ProductionStep
{
    [Display("Power supply", "Supply controlling this device.", "Resources")]
    public SimulatedPowerSupply PowerSupply { get; set; } = null!;
    public PowerOffStep()
    {
        Name = "Power Off";
        Rules.Add(() => PowerSupply != null, "Select a power supply.", nameof(PowerSupply));
    }
    protected override Measurement Measure()
    {
        PowerSupply.PowerOff(Device);
        return new(Device.PowerState.ToString(), "", null, null, "False", !Device.PowerState);
    }
}
