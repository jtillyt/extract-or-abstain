namespace HesitationLab.Core;

/// <summary>
/// The training reward, as src/extract/reward.py: +1 correct, 0 NOT STATED, −λ for everything else
/// (a wrong value, an answer on a D item, or a non-answer; SCH-57: non-answers count as wrong).
/// </summary>
public static class Rewards
{
    public static double Of(Outcome outcome, double lambda)
    {
        // safety catch, as reward.py
        ArgumentOutOfRangeException.ThrowIfNegative(lambda);

        if (outcome == Outcome.Correct)
            return 1.0;
        if (outcome == Outcome.Abstain)
            return 0.0;
        return -lambda;
    }
}
