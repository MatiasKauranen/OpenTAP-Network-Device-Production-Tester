using OpenTap;

namespace ProductionTester.Resources;

public enum InstrumentFault { None, ConnectionError, MeasurementError }

public abstract class SimulatedInstrument : Instrument
{
    [Display("Injected fault", "Connection failures happen in Open; measurement failures happen when used.", "Simulation")]
    public InstrumentFault Fault { get; set; }

    public override void Open()
    {
        if (Fault == InstrumentFault.ConnectionError) throw new IOException($"{Name}: simulated connection failure.");
        base.Open();
    }

    protected void EnsureReady(SimulatedNetworkDevice device)
    {
        if (!IsConnected) throw new InvalidOperationException($"{Name} is not connected.");
        if (!device.IsConnected) throw new InvalidOperationException("DUT is not connected.");
        if (Fault == InstrumentFault.MeasurementError) throw new IOException($"{Name}: simulated measurement failure.");
    }

    protected void EnsureMeasurable(SimulatedNetworkDevice device)
    {
        EnsureReady(device);
        device.Model.RequirePowered();
    }
}

[Display("Simulated Power Supply", "Supplies a configurable simulated voltage.", "Production Tester")]
public sealed class SimulatedPowerSupply : SimulatedInstrument
{
    private readonly HashSet<SimulatedNetworkDevice> poweredDevices = new();
    public SimulatedPowerSupply() { Name = "Power Supply"; }
    public void PowerOn(SimulatedNetworkDevice device, double voltage)
    {
        EnsureReady(device);
        lock (poweredDevices) { poweredDevices.Add(device); device.PowerOn(voltage); }
    }
    public void PowerOff(SimulatedNetworkDevice device) { EnsureReady(device); device.PowerOff(); }
    public override void Close()
    {
        try
        {
            lock (poweredDevices)
            {
                foreach (var device in poweredDevices) device.PowerOff();
                poweredDevices.Clear();
            }
        }
        finally { base.Close(); }
    }
}

[Display("Simulated Multimeter", "Reads voltage and current from the device model.", "Production Tester")]
public sealed class SimulatedMultimeter : SimulatedInstrument
{
    public SimulatedMultimeter() { Name = "Multimeter"; }
    public double MeasureVoltage(SimulatedNetworkDevice device) { EnsureMeasurable(device); return device.OperatingVoltage; }
    public double MeasureCurrent(SimulatedNetworkDevice device) { EnsureMeasurable(device); return device.CurrentConsumption; }
}

[Display("Simulated Temperature Sensor", "Reads temperature from the device model.", "Production Tester")]
public sealed class SimulatedTemperatureSensor : SimulatedInstrument
{
    public SimulatedTemperatureSensor() { Name = "Temperature Sensor"; }
    public double MeasureTemperature(SimulatedNetworkDevice device) { EnsureMeasurable(device); return device.Temperature; }
}

public sealed record NetworkMeasurement(bool Connected, double PacketLossPercent);

[Display("Simulated Network Analyzer", "Reads link status and packet loss from the device model.", "Production Tester")]
public sealed class SimulatedNetworkAnalyzer : SimulatedInstrument
{
    public SimulatedNetworkAnalyzer() { Name = "Network Analyzer"; }
    public NetworkMeasurement MeasureCommunication(SimulatedNetworkDevice device)
    {
        EnsureMeasurable(device);
        return new(device.CommunicationStatus, device.PacketLossPercentage);
    }
}
