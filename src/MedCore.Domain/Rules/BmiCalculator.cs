namespace MedCore.Domain.Rules;

/// <summary>
/// BMI is derived, never entered by hand: two sources of truth for one number is
/// how clinical records drift.
/// </summary>
public static class BmiCalculator
{
    public static decimal? Compute(decimal? heightCm, decimal? weightKg)
    {
        if (heightCm is null || weightKg is null) return null;
        if (heightCm <= 0 || weightKg <= 0) return null;

        var heightM = heightCm.Value / 100m;
        var bmi = weightKg.Value / (heightM * heightM);
        return Math.Round(bmi, 1, MidpointRounding.AwayFromZero);
    }

    public static string Classify(decimal bmi) => bmi switch
    {
        < 18.5m => "Underweight",
        < 25m => "Normal",
        < 30m => "Overweight",
        _ => "Obese"
    };
}
