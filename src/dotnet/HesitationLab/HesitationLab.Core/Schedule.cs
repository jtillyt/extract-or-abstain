namespace HesitationLab.Core;

/// <summary>constant_with_warmup: linear warm-up over the first <c>warmup</c> steps, then the peak.</summary>
public static class Schedule
{
    /// <param name="step">1-based step number.</param>
    public static double LearningRate(int step, double peak, int warmup)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(step, 1);
        if (warmup <= 0 || step >= warmup)
            return peak;
        return peak * step / warmup;
    }
}
