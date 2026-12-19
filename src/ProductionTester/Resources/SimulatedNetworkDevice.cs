using System.ComponentModel;
using System.Xml.Serialization;
using OpenTap;
using ProductionTester.Simulation;

namespace ProductionTester.Resources;

[Display("Simulated Network Device", "A deterministic network DUT; no physical hardware is accessed.", "Production Tester")]
public sealed class SimulatedNetworkDevice : Dut
{
    [Display("Serial number", "Production tracking identifier.", "Device")]
    public string SerialNumber { get; set; } = "NET-0001";

    [Display("Scenario", "Applied when the DUT is opened by OpenTAP.", "Simulation")]
    public SimulationScenario Scenario { get; set; }

    [Browsable(false), XmlIgnore] public NetworkDeviceModel Model { get; } = new();
    [XmlIgnore] public string FirmwareVersion => Model.FirmwareVersion;
    [XmlIgnore] public bool PowerState => Model.IsPowered;
    [XmlIgnore, Unit("V")] public double OperatingVoltage => Model.Voltage;
    [XmlIgnore, Unit("mA")] public double CurrentConsumption => Model.CurrentMilliAmps;
    [XmlIgnore, Unit("°C")] public double Temperature => Model.TemperatureCelsius;
    [XmlIgnore] public bool CommunicationStatus => Model.CommunicationOk;
    [XmlIgnore, Unit("%", UseEngineeringPrefix: false)] public double PacketLossPercentage => Model.PacketLossPercent;

    public SimulatedNetworkDevice()
    {
        Name = "Network DUT";
        Rules.Add(() => !string.IsNullOrWhiteSpace(SerialNumber), "Serial number is required.", nameof(SerialNumber));
    }

    public override void Open()
    {
        Model.Reset(Scenario);
        base.Open();
    }

    public void PowerOn(double voltage)
    {
        if (!IsConnected) throw new InvalidOperationException("DUT is not open.");
        Model.PowerOn(voltage);
    }

    // Idempotent and safe even during partial initialization or abort.
    public void PowerOff() => Model.PowerOff();
    public override void Close()
    {
        try { PowerOff(); }
        finally { base.Close(); }
    }
}
