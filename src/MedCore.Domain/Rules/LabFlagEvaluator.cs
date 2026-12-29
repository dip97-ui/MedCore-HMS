using System.Globalization;
using MedCore.Domain;

namespace MedCore.Domain.Rules;

/// <summary>
/// Turns a raw lab value into a reference-range flag. Values that cannot be
/// parsed as numbers (for example "Reactive", "Negative") stay Normal and the
/// technician marks the flag by hand.
/// </summary>
public static class LabFlagEvaluator
{
    public static LabResultFlag Evaluate(string value, decimal? refLow, decimal? refHigh)
    {
        if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var numeric))
            return LabResultFlag.Normal;

        if (refLow is null && refHigh is null) return LabResultFlag.Normal;

        if (refLow is not null && numeric < refLow) return LabResultFlag.Low;
        if (refHigh is not null && numeric > refHigh) return LabResultFlag.High;
        return LabResultFlag.Normal;
    }
}
