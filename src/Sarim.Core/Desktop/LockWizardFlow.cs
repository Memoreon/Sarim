namespace Sarim.Core.Desktop;

/// <summary>
/// Step navigation of the desktop lock wizard: what to lock, kind of lock, details, review. When the wizard is
/// opened from a "Kinds of lock" card the kind is already chosen, so the kind step is skipped in both directions
/// and the visible numbering becomes 1–3.
/// </summary>
public static class LockWizardFlow
{
    public const int TargetStep = 0;
    public const int KindStep = 1;
    public const int DetailsStep = 2;
    public const int ReviewStep = 3;
    public const int StepCount = 4;

    public static int Next(int step, bool kindPreselected)
    {
        if (step >= ReviewStep) return ReviewStep;
        if (kindPreselected && step == TargetStep) return DetailsStep;
        return Math.Max(step, TargetStep) + 1;
    }

    public static int Previous(int step, bool kindPreselected)
    {
        if (step <= TargetStep) return TargetStep;
        if (kindPreselected && step == DetailsStep) return TargetStep;
        return Math.Min(step, ReviewStep) - 1;
    }

    public static int VisibleStepCount(bool kindPreselected) => kindPreselected ? StepCount - 1 : StepCount;

    /// <summary>One-based number shown to the user ("Step 2 of 3").</summary>
    public static int DisplayNumber(int step, bool kindPreselected) =>
        kindPreselected && step > KindStep ? step : step + 1;
}
