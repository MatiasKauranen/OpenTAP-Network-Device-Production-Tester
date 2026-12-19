namespace ProductionTester.Simulation;

/// <summary>Inclusive limits; invalid settings are programming/configuration errors.</summary>
public static class Acceptance
{
    public static bool Within(double value, double lower, double upper)
    {
        if (!ValidLimits(lower, upper)) throw new ArgumentException("Limits must be finite and lower must not exceed upper.");
        if (!double.IsFinite(value)) throw new InvalidOperationException("Instrument returned a non-finite measurement.");
        return value >= lower && value <= upper;
    }

    public static bool ValidLimits(double lower, double upper) => double.IsFinite(lower) && double.IsFinite(upper) && lower <= upper;
    public static bool FirmwareMatches(string actual, string expected) => string.Equals(actual, expected, StringComparison.Ordinal);
    public static bool CommunicationPasses(bool connected, double packetLoss, double maximumLoss) =>
        Within(packetLoss, 0, maximumLoss) && connected;
}
