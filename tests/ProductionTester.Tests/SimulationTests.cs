using ProductionTester.Resources;
using ProductionTester.Simulation;
using ProductionTester.Steps;
using Xunit;

namespace ProductionTester.Tests;

public sealed class SimulationTests
{
    public SimulationTests()
    {
        // The engine can select the sole configured resource when constructing a step.
        // Isolate unit tests from benches registered by integration tests.
        OpenTap.ComponentSettings.SettingsDirectoryRoot = Path.Combine(AppContext.BaseDirectory, "TestResults", Guid.NewGuid().ToString("N"), "Settings");
        OpenTap.ComponentSettings.PersistSettingGroups = false;
    }
    [Theory]
    [InlineData(4.749, 4.75, 5.25, false)]
    [InlineData(4.75, 4.75, 5.25, true)]
    [InlineData(5, 4.75, 5.25, true)]
    [InlineData(5.25, 4.75, 5.25, true)]
    [InlineData(5.251, 4.75, 5.25, false)]
    [InlineData(100, 100, 500, true)]
    [InlineData(500, 100, 500, true)]
    [InlineData(99.9, 100, 500, false)]
    [InlineData(500.1, 100, 500, false)]
    [InlineData(0, 0, 70, true)]
    [InlineData(70, 0, 70, true)]
    [InlineData(-0.1, 0, 70, false)]
    [InlineData(70.1, 0, 70, false)]
    [InlineData(5, 5, 5, true)]
    public void LimitsAreInclusive(double value, double lower, double upper, bool expected) =>
        Assert.Equal(expected, Acceptance.Within(value, lower, upper));

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonFiniteMeasurementsAreErrors(double value) =>
        Assert.Throws<InvalidOperationException>(() => Acceptance.Within(value, 0, 1));

    [Theory]
    [InlineData(2, 1)]
    [InlineData(double.NaN, 1)]
    [InlineData(0, double.PositiveInfinity)]
    public void InvalidLimitsAreErrors(double lower, double upper) =>
        Assert.Throws<ArgumentException>(() => Acceptance.Within(1, lower, upper));

    [Theory]
    [InlineData(SimulationScenario.Healthy, 5, 250, 35, "1.0.0", true, 0.1)]
    [InlineData(SimulationScenario.VoltageOutsideLimits, 6, 250, 35, "1.0.0", true, 0.1)]
    [InlineData(SimulationScenario.ExcessiveCurrent, 5, 750, 35, "1.0.0", true, 0.1)]
    [InlineData(SimulationScenario.IncorrectFirmware, 5, 250, 35, "0.9.0", true, 0.1)]
    [InlineData(SimulationScenario.ExcessiveTemperature, 5, 250, 85, "1.0.0", true, 0.1)]
    [InlineData(SimulationScenario.CommunicationFailure, 5, 250, 35, "1.0.0", false, 100)]
    public void ScenariosAreReproducible(SimulationScenario scenario, double voltage, double current, double temperature,
        string firmware, bool connected, double loss)
    {
        var model = new NetworkDeviceModel();
        for (int repeat = 0; repeat < 3; repeat++)
        {
            model.Reset(scenario);
            model.PowerOn(5);
            Assert.Equal(voltage, model.Voltage);
            Assert.Equal(current, model.CurrentMilliAmps);
            Assert.Equal(temperature, model.TemperatureCelsius);
            Assert.Equal(firmware, model.FirmwareVersion);
            Assert.Equal(connected, model.CommunicationOk);
            Assert.Equal(loss, model.PacketLossPercent);
        }
    }

    [Fact]
    public void StateTransitionsAndResetAreSafe()
    {
        var device = new SimulatedNetworkDevice();
        Assert.Throws<InvalidOperationException>(() => device.PowerOn(5));
        device.Open();
        try
        {
            Assert.True(device.IsConnected);
            Assert.False(device.PowerState);
            Assert.Throws<InvalidOperationException>(device.Model.RequirePowered);
            device.PowerOn(5);
            Assert.True(device.PowerState);
            device.PowerOff(); device.PowerOff();
            Assert.False(device.PowerState);
            Assert.Equal(0, device.CurrentConsumption);
            device.PowerOn(5);
        }
        finally { device.Close(); }
        Assert.False(device.PowerState);
        Assert.False(device.IsConnected);
        Assert.False(device.CommunicationStatus);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(12.1)]
    [InlineData(double.NaN)]
    public void InvalidSupplySettingsDoNotPowerDevice(double voltage)
    {
        var model = new NetworkDeviceModel();
        Assert.Throws<ArgumentOutOfRangeException>(() => model.PowerOn(voltage));
        Assert.False(model.IsPowered);
    }

    [Theory]
    [InlineData("1.0.0", "1.0.0", true)]
    [InlineData("1.0.0", "1.0.1", false)]
    [InlineData("1.0.0-beta", "1.0.0-BETA", false)]
    [InlineData("1.0.0 ", "1.0.0", false)]
    public void FirmwareUsesExactMatch(string actual, string expected, bool passes) =>
        Assert.Equal(passes, Acceptance.FirmwareMatches(actual, expected));

    [Theory]
    [InlineData(true, 0, 1, true)]
    [InlineData(true, 1, 1, true)]
    [InlineData(true, 1.01, 1, false)]
    [InlineData(false, 0, 1, false)]
    [InlineData(false, 100, 100, false)]
    public void CommunicationRequiresLinkAndLoss(bool connected, double loss, double limit, bool expected) =>
        Assert.Equal(expected, Acceptance.CommunicationPasses(connected, loss, limit));

    [Fact]
    public void InstrumentsRejectDisconnectedAndUnpoweredMeasurements()
    {
        var dut = new SimulatedNetworkDevice();
        var meter = new SimulatedMultimeter();
        Assert.Throws<InvalidOperationException>(() => meter.MeasureVoltage(dut));
        dut.Open(); meter.Open();
        try
        {
            Assert.Throws<InvalidOperationException>(() => meter.MeasureVoltage(dut));
            dut.PowerOn(5);
            Assert.Equal(5, meter.MeasureVoltage(dut));
            meter.Fault = InstrumentFault.MeasurementError;
            Assert.Throws<IOException>(() => meter.MeasureCurrent(dut));
        }
        finally { meter.Close(); dut.Close(); }
    }

    [Fact]
    public void ConnectionFailureDoesNotMarkInstrumentConnected()
    {
        var meter = new SimulatedMultimeter { Fault = InstrumentFault.ConnectionError };
        Assert.Throws<IOException>(meter.Open);
        Assert.False(meter.IsConnected);
    }

    [Fact]
    public void EditorValidationReportsInvalidSettings()
    {
        var voltage = new VoltageTestStep { LowerLimit = 6, UpperLimit = 4 };
        Assert.Contains("Limits", voltage.Error);
        Assert.Contains("DUT", ((System.ComponentModel.IDataErrorInfo)voltage)[nameof(voltage.Device)]);
        Assert.Contains("multimeter", ((System.ComponentModel.IDataErrorInfo)voltage)[nameof(voltage.Multimeter)]);
        var firmware = new FirmwareVersionTestStep { ExpectedVersion = "" };
        Assert.Contains("firmware", firmware.Error);
        var communication = new CommunicationTestStep { MaximumPacketLoss = 101 };
        Assert.Contains("packet loss", communication.Error);
    }
}
