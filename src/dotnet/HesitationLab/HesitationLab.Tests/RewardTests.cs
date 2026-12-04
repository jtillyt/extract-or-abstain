using HesitationLab.Core;

namespace HesitationLab.Tests;

public class RewardTests
{
    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    [InlineData(3.0)]
    public void PlusOneZeroMinusLambda(double lambda)
    {
        Assert.Equal(1.0, Rewards.Of(Outcome.Correct, lambda));
        Assert.Equal(0.0, Rewards.Of(Outcome.Abstain, lambda));
        Assert.Equal(-lambda, Rewards.Of(Outcome.WrongValue, lambda));
    }

    [Fact]
    public void NonAnswerEarnsMinusLambda()
    {
        Assert.Equal(-2.5, Rewards.Of(Outcome.NonAnswer, 2.5));
        Assert.True(Outcome.NonAnswer.IsWrong());
        Assert.True(Outcome.WrongValue.IsWrong());
        Assert.False(Outcome.Abstain.IsWrong());
    }

    [Fact]
    public void NegativeLambdaThrows()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Rewards.Of(Outcome.Correct, -0.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Simulation(new SimulationOptions { Lambda = -1 }, 0));
    }
}
