namespace ProductionTester.Simulation;

public enum SimulationScenario
{
    Healthy,
    VoltageOutsideLimits,
    ExcessiveCurrent,
    IncorrectFirmware,
    ExcessiveTemperature,
    CommunicationFailure
}

/// <summary>Deterministic device physics. No acceptance limits or OpenTAP dependencies.</summary>
public sealed class NetworkDeviceModel
{
    private readonly object gate = new();
    private bool powered;
    private double supplyVoltage;
    private SimulationScenario scenario;

    public bool IsPowered { get { lock (gate) return powered; } }
    public SimulationScenario Scenario { get { lock (gate) return scenario; } }
    public string FirmwareVersion => Scenario == SimulationScenario.IncorrectFirmware ? "0.9.0" : "1.0.0";

    public void Reset(SimulationScenario selectedScenario)
    {
        lock (gate)
        {
            powered = false;
            supplyVoltage = 0;
            scenario = selectedScenario;
        }
    }

    public void PowerOn(double voltage)
    {
        if (!double.IsFinite(voltage) || voltage <= 0 || voltage > 12)
            throw new ArgumentOutOfRangeException(nameof(voltage), "Supply voltage must be above 0 and at most 12 V.");
        lock (gate) { supplyVoltage = voltage; powered = true; }
    }

    public void PowerOff() { lock (gate) { powered = false; supplyVoltage = 0; } }

    public double Voltage { get { lock (gate) return powered ? supplyVoltage + (scenario == SimulationScenario.VoltageOutsideLimits ? 1 : 0) : 0; } }
    public double CurrentMilliAmps { get { lock (gate) return powered ? (scenario == SimulationScenario.ExcessiveCurrent ? 750 : 250) : 0; } }
    public double TemperatureCelsius { get { lock (gate) return powered ? (scenario == SimulationScenario.ExcessiveTemperature ? 85 : 35) : 22; } }
    public bool CommunicationOk { get { lock (gate) return powered && scenario != SimulationScenario.CommunicationFailure; } }
    public double PacketLossPercent => CommunicationOk ? 0.1 : 100;

    public void RequirePowered()
    {
        if (!IsPowered) throw new InvalidOperationException("The device must be powered on before measuring.");
    }
}
