namespace GHelper.Battery;

internal sealed class BatteryIntelligence
{
    private double? averageWatts;
    private long lastSample;

    internal void Reset()
    {
        averageWatts = null;
        lastSample = 0;
    }

    internal double? Observe(double? watts, long now)
    {
        if (watts is not (> 0 and <= 250))
        {
            Reset();
            return null;
        }

        long elapsed = now - lastSample;
        if (averageWatts is null || elapsed > 30_000)
            averageWatts = watts;
        else if (elapsed >= 1000)
            averageWatts += (watts.Value - averageWatts.Value) * (1 - Math.Exp(-elapsed / 20_000d));
        else
            return averageWatts;

        lastSample = now;
        return averageWatts;
    }

    internal static double? EnergyWh(decimal? milliWattHours) =>
        milliWattHours is > 0 and <= 300_000 ? (double)milliWattHours.Value / 1000 : null;

    internal static double? RuntimeMinutes(double? energy, double? watts) =>
        energy is > 0 && watts is >= 0.5 ? Math.Min(24 * 60, energy.Value / watts.Value * 60) : null;

    internal static double? HealthPercent(double? full, double? design) =>
        full is > 0 && design is > 0 ? full.Value / design.Value * 100 : null;

    internal static double? ChargingMinutes(double? remaining, double? full, double? watts, int limit)
    {
        if (remaining is not > 0 || full is not > 0 || limit is < 40 or > 100) return null;
        return RuntimeMinutes(full.Value * limit / 100 - remaining.Value, watts);
    }

    internal static double? PowerBudget(double? energy, int hours) =>
        energy is > 0 && hours is >= 1 and <= 6 ? energy.Value / hours : null;
}
