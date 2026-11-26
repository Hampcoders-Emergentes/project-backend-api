namespace Hampcoders.Electrolink.API.Shared.Domain.Energy;

public static class ChangeRate
{
    /// <summary>Percentage change from baseline to current; null when the baseline is zero.</summary>
    public static double? Percent(double baseline, double current) =>
        Math.Abs(baseline) < 1e-9 ? null : Math.Round((current - baseline) / baseline * 100, 2);
}
