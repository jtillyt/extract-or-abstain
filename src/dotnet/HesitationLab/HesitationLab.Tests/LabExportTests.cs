using System.Text.Json;
using HesitationLab.Core;

namespace HesitationLab.Tests;

public class LabExportTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private static (Simulation Sim, StepResult Last) Stepped(SimulationOptions options, int steps)
    {
        var sim = new Simulation(options, 7);
        StepResult? last = null;
        for (var i = 0; i < steps; i++)
            last = sim.Step();
        return (sim, last!);
    }

    [Fact]
    public void Settings_block_has_every_setting_and_the_step()
    {
        var options = new SimulationOptions { Lambda = 3, Scaling = Scaling.Batch, GroupSize = 6, PromptsPerStep = 20, FormatErrorRate = 0.05 };
        var (sim, last) = Stepped(options, 3);

        var s = Parse(LabExport.ToJson(sim, last, options, 0, null)).GetProperty("settings");

        Assert.Equal(3.0, s.GetProperty("lambda").GetDouble());
        Assert.Equal("batch", s.GetProperty("scaling").GetString());
        Assert.Equal(6, s.GetProperty("G").GetInt32());
        Assert.Equal(20, s.GetProperty("K").GetInt32());
        Assert.Equal(SimulationOptions.DefaultLearningRate, s.GetProperty("peakLr").GetDouble());
        Assert.Equal(5, s.GetProperty("warmupSteps").GetInt32());
        Assert.Equal(last.LearningRate, s.GetProperty("lrThisStep").GetDouble(), 6);
        Assert.Equal(0.05, s.GetProperty("formatErrorRate").GetDouble());
        Assert.Equal("perItem", s.GetProperty("policy").GetString());
        Assert.Equal("uniform(theta=-2)", s.GetProperty("init").GetString());
        Assert.Equal(7, s.GetProperty("seed").GetInt32());
        Assert.Equal(3, s.GetProperty("step").GetInt32());
        Assert.Equal(last.Epoch, s.GetProperty("epoch").GetInt32());
    }

    [Fact]
    public void Group_block_matches_the_step_and_the_policy_after_it()
    {
        var options = new SimulationOptions { PromptsPerStep = 40 }; // every item is in the batch
        var (sim, last) = Stepped(options, 2);
        var group = last.Groups.First(g => g.Item.Index == 3);

        var g = Parse(LabExport.ToJson(sim, last, options, 3, null)).GetProperty("group");

        Assert.True(g.GetProperty("inLastBatch").GetBoolean());
        Assert.Equal(group.Item.Label, g.GetProperty("item").GetString());
        Assert.Equal("A", g.GetProperty("variant").GetString());
        Assert.Equal(group.AbstainProbability, g.GetProperty("piAbstainBefore").GetDouble(), 6);
        Assert.Equal(Simulation.Logit(group.AbstainProbability), g.GetProperty("thetaBefore").GetDouble(), 6);
        Assert.Equal(sim.Theta(3), g.GetProperty("thetaAfter").GetDouble(), 6);
        Assert.Equal(sim.AbstainProbability(3), g.GetProperty("piAbstainAfter").GetDouble(), 6);
        Assert.Equal(group.Mean, g.GetProperty("mean").GetDouble(), 6);
        Assert.Equal(group.Std, g.GetProperty("std").GetDouble(), 6);
        Assert.Equal("n-1", g.GetProperty("stdKind").GetString());
        Assert.Equal(Advantages.Eps, g.GetProperty("eps").GetDouble());
        Assert.Equal(group.Divisor, g.GetProperty("divisor").GetDouble(), 6);
        Assert.Equal(last.BatchStd, g.GetProperty("batchStd").GetDouble(), 6);

        var samples = g.GetProperty("samples").EnumerateArray().ToArray();
        Assert.Equal(group.Samples.Length, samples.Length);
        for (var i = 0; i < samples.Length; i++)
        {
            Assert.Equal(group.Samples[i].Reward, samples[i].GetProperty("r").GetDouble(), 6);
            Assert.Equal(group.Samples[i].Advantage, samples[i].GetProperty("A").GetDouble(), 6);
        }
    }

    [Fact]
    public void Group_reports_the_score_sum_and_the_theta_step_it_implies()
    {
        var options = new SimulationOptions { PromptsPerStep = 40 }; // every item exactly once
        var (sim, last) = Stepped(options, 6); // past warm-up
        var group = last.Groups.First(g => g.Item.Index == 30);

        var g = Parse(LabExport.ToJson(sim, last, options, 30, null)).GetProperty("group");

        var pi = group.AbstainProbability;
        var sum = group.Samples.Sum(s => s.Advantage * (s.Action == Choice.Abstain ? 1 - pi : -pi));
        Assert.Equal(sum, g.GetProperty("scoreSum").GetDouble(), 6);
        var delta = g.GetProperty("thetaAfter").GetDouble() - g.GetProperty("thetaBefore").GetDouble();
        Assert.Equal(last.LearningRate / (40 * options.GroupSize) * sum, delta, 5);
    }

    [Fact]
    public void Item_not_in_the_batch_says_so_and_still_gives_its_policy()
    {
        var options = new SimulationOptions { PromptsPerStep = 1 };
        var (sim, last) = Stepped(options, 1);
        var missing = Enumerable.Range(0, sim.Items.Count).First(i => last.Groups.All(g => g.Item.Index != i));

        var g = Parse(LabExport.ToJson(sim, last, options, missing, null)).GetProperty("group");

        Assert.False(g.GetProperty("inLastBatch").GetBoolean());
        Assert.Equal(sim.AbstainProbability(missing), g.GetProperty("piAbstainNow").GetDouble(), 6);
        Assert.False(g.TryGetProperty("samples", out _));
    }

    [Fact]
    public void Before_any_step_there_is_no_last_step_block()
    {
        var options = new SimulationOptions();
        var sim = new Simulation(options, 0);

        var root = Parse(LabExport.ToJson(sim, null, options, 0, null));

        Assert.Equal(0, root.GetProperty("settings").GetProperty("step").GetInt32());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("lastStep").ValueKind);
        Assert.False(root.GetProperty("group").GetProperty("inLastBatch").GetBoolean());
    }

    [Fact]
    public void Last_step_block_carries_the_step_stats()
    {
        var options = new SimulationOptions { PromptsPerStep = 40 };
        var (sim, last) = Stepped(options, 4);

        var ls = Parse(LabExport.ToJson(sim, last, options, 0, null)).GetProperty("lastStep");

        Assert.Equal(last.Stats.A.Correct, ls.GetProperty("A").GetProperty("correct").GetDouble(), 4);
        Assert.Equal(last.Stats.D.Abstain, ls.GetProperty("D").GetProperty("abstain").GetDouble(), 4);
        Assert.Equal(last.Stats.A.Outcomes3, ls.GetProperty("A").GetProperty("groups").GetProperty("three").GetDouble(), 4);
        Assert.Equal(last.Stats.FracRewardZeroStd, ls.GetProperty("fracRewardZeroStd").GetDouble(), 4);
        Assert.Equal(last.Stats.MeanReward, ls.GetProperty("meanReward").GetDouble(), 4);
        Assert.Equal(last.BatchStd, ls.GetProperty("batchStd").GetDouble(), 4);
    }

    [Fact]
    public void Policy_lists_every_item()
    {
        var options = new SimulationOptions();
        var (sim, last) = Stepped(options, 2);

        var policy = Parse(LabExport.ToJson(sim, last, options, 0, null)).GetProperty("policy").EnumerateArray().ToArray();

        Assert.Equal(sim.Items.Count, policy.Length);
        Assert.Equal(sim.Items[5].Label, policy[5].GetProperty("item").GetString());
        Assert.Equal(sim.AbstainProbability(5), policy[5].GetProperty("piAbstain").GetDouble(), 4);
    }

    [Fact]
    public void Shared_mode_exports_w_and_b()
    {
        var options = new SimulationOptions { Mode = PolicyMode.Shared };
        var (sim, last) = Stepped(options, 2);

        var s = Parse(LabExport.ToJson(sim, last, options, 0, null)).GetProperty("settings");

        Assert.Equal("shared", s.GetProperty("policy").GetString());
        Assert.Equal(sim.W, s.GetProperty("w").GetDouble(), 6);
        Assert.Equal(sim.B, s.GetProperty("b").GetDouble(), 6);
    }

    [Fact]
    public void Note_and_app_version_are_included()
    {
        var options = new SimulationOptions();
        var sim = new Simulation(options, 0);

        var root = Parse(LabExport.ToJson(sim, null, options, 0, "expected D abstain to rise"));

        Assert.Equal("expected D abstain to rise", root.GetProperty("note").GetString());
        Assert.Equal(LabExport.AppVersion, root.GetProperty("app").GetString());
    }

    [Fact]
    public void Settings_changed_since_the_step_are_flagged()
    {
        var options = new SimulationOptions { Lambda = 1 };
        var (sim, last) = Stepped(options, 1);
        sim.Options = options with { Lambda = 3 };

        var root = Parse(LabExport.ToJson(sim, last, options, 0, null));

        Assert.Equal(1.0, root.GetProperty("settings").GetProperty("lambda").GetDouble());
        Assert.Equal(3.0, root.GetProperty("pendingSettings").GetProperty("lambda").GetDouble());
    }
}
