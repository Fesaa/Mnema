using System;
using System.Collections.Generic;
using System.Linq;
using Mnema.API;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Services.ReleaseFiltering;
using Xunit;

namespace Mnema.Tests.Services;

public class ReleaseFilterPipelineTests
{
    private static ReleaseContext Ctx(string title, int? seeders = 10, long? sizeBytes = null, double? ageHours = 1,
        bool? trusted = false, string description = "", string category = "")
    {
        return new ReleaseContext
        {
            Provider = Provider.Nyaa,
            Title = title,
            Description = description,
            Category = category,
            SizeBytes = sizeBytes,
            Seeders = seeders,
            AgeHours = ageHours,
            Trusted = trusted,
            ReleaseDateUtc = DateTime.UtcNow.AddHours(-(ageHours ?? 0)),
        };
    }

    private static ReleaseFilterRule Rule(ReleaseFilterField field, ReleaseFilterOperator op, string value,
        ReleaseFilterAction action, int score = 0, int order = 0, string name = "rule")
    {
        return new ReleaseFilterRule
        {
            Id = Guid.NewGuid(),
            Name = name,
            Field = field,
            Operator = op,
            Value = value,
            Action = action,
            Score = score,
            Order = order,
            Enabled = true,
            CreatedUtc = DateTime.UtcNow,
        };
    }

    [Fact]
    public void RejectRule_FirstMatchWins()
    {
        var pipeline = ReleaseFilterPipeline.Build([
            Rule(ReleaseFilterField.Title, ReleaseFilterOperator.Contains, "MTL", ReleaseFilterAction.Reject, name: "no-mtl"),
            Rule(ReleaseFilterField.Title, ReleaseFilterOperator.Contains, "MTL", ReleaseFilterAction.Reject, name: "second"),
        ]);

        var result = pipeline.Evaluate(Ctx("[Group] Series - Ch 1 [MTL]"));

        Assert.True(result.Rejected);
        Assert.Contains("no-mtl", result.Reason);
    }

    [Fact]
    public void RejectRule_StopsScoreAccumulation()
    {
        var pipeline = ReleaseFilterPipeline.Build([
            Rule(ReleaseFilterField.Trusted, ReleaseFilterOperator.Equals, "true", ReleaseFilterAction.Score, score: 5, order: 0),
            Rule(ReleaseFilterField.Title, ReleaseFilterOperator.Contains, "raw", ReleaseFilterAction.Reject, order: 1),
        ]);

        var result = pipeline.Evaluate(Ctx("[G] Series raw", trusted: true));

        Assert.True(result.Rejected);
        Assert.Equal(5, result.Score);
    }

    [Fact]
    public void ScoreRules_Accumulate()
    {
        var pipeline = ReleaseFilterPipeline.Build([
            Rule(ReleaseFilterField.Trusted, ReleaseFilterOperator.Equals, "true", ReleaseFilterAction.Score, score: 5),
            Rule(ReleaseFilterField.Seeders, ReleaseFilterOperator.GreaterThan, "50", ReleaseFilterAction.Score, score: 3),
            Rule(ReleaseFilterField.Title, ReleaseFilterOperator.Contains, "official", ReleaseFilterAction.Score, score: -2),
        ]);

        var result = pipeline.Evaluate(Ctx("[G] Series ch 1", seeders: 100, trusted: true));

        Assert.False(result.Rejected);
        Assert.Equal(8, result.Score);
    }

    [Fact]
    public void TextOperators_AreCaseInsensitive()
    {
        var pipeline = ReleaseFilterPipeline.Build([
            Rule(ReleaseFilterField.Title, ReleaseFilterOperator.Contains, "mtl", ReleaseFilterAction.Reject),
        ]);

        Assert.True(pipeline.Evaluate(Ctx("Series [MTL]")).Rejected);
        Assert.False(pipeline.Evaluate(Ctx("Series [English]")).Rejected);
    }

    [Fact]
    public void Regex_IsCompiledAndMatches()
    {
        var pipeline = ReleaseFilterPipeline.Build([
            Rule(ReleaseFilterField.Title, ReleaseFilterOperator.Regex, @"\[v\d+\]", ReleaseFilterAction.Reject),
        ]);

        Assert.True(pipeline.Evaluate(Ctx("[G] Series ch 1 [v2]")).Rejected);
        Assert.False(pipeline.Evaluate(Ctx("[G] Series ch 1")).Rejected);
    }

    [Fact]
    public void InvalidRegex_NeverMatches()
    {
        var pipeline = ReleaseFilterPipeline.Build([
            Rule(ReleaseFilterField.Title, ReleaseFilterOperator.Regex, "([", ReleaseFilterAction.Reject),
        ]);

        Assert.False(pipeline.Evaluate(Ctx("anything ([")).Rejected);
    }

    [Fact]
    public void OperatorNotAllowedForField_NeverMatches()
    {
        // GreaterThan is not a text operator, rule should be inert
        var pipeline = ReleaseFilterPipeline.Build([
            Rule(ReleaseFilterField.Title, ReleaseFilterOperator.GreaterThan, "5", ReleaseFilterAction.Reject),
        ]);

        Assert.False(pipeline.Evaluate(Ctx("anything")).Rejected);
    }

    [Fact]
    public void NullNumericValue_OnlyMatchesNegativeOperators()
    {
        var greater = ReleaseFilterPipeline.Build([
            Rule(ReleaseFilterField.Seeders, ReleaseFilterOperator.GreaterThan, "5", ReleaseFilterAction.Reject),
        ]);
        var notEquals = ReleaseFilterPipeline.Build([
            Rule(ReleaseFilterField.Seeders, ReleaseFilterOperator.NotEquals, "5", ReleaseFilterAction.Reject),
        ]);

        Assert.False(greater.Evaluate(Ctx("x", seeders: null)).Rejected);
        Assert.True(notEquals.Evaluate(Ctx("x", seeders: null)).Rejected);
    }

    [Fact]
    public void SizeBytes_ParsedAsNumber()
    {
        var pipeline = ReleaseFilterPipeline.Build([
            Rule(ReleaseFilterField.SizeBytes, ReleaseFilterOperator.LessThan, "1073741824", ReleaseFilterAction.Reject), // < 1 GiB
        ]);

        Assert.True(pipeline.Evaluate(Ctx("x", sizeBytes: 500_000_000)).Rejected);
        Assert.False(pipeline.Evaluate(Ctx("x", sizeBytes: 2_000_000_000)).Rejected);
    }

    [Fact]
    public void SelectBest_HighestScoreWins()
    {
        var low = new ReleaseCandidate<string>("low", new ReleaseEvaluation(false, null, 1, null), 100, DateTime.UtcNow);
        var high = new ReleaseCandidate<string>("high", new ReleaseEvaluation(false, null, 5, null), 1, DateTime.UtcNow.AddDays(-1));

        var best = ReleaseFilterPipeline.SelectBest([low, high], ReleaseTieBreak.Seeders);

        Assert.Equal("high", best!.Item);
    }

    [Fact]
    public void SelectBest_TieBreakSeeders()
    {
        var oldSeeded = new ReleaseCandidate<string>("old-seeded", new ReleaseEvaluation(false, null, 3, null), 50, DateTime.UtcNow.AddDays(-10));
        var newUnseeded = new ReleaseCandidate<string>("new-unseeded", new ReleaseEvaluation(false, null, 3, null), 0, DateTime.UtcNow);

        var best = ReleaseFilterPipeline.SelectBest([newUnseeded, oldSeeded], ReleaseTieBreak.Seeders);

        Assert.Equal("old-seeded", best!.Item);
    }

    [Fact]
    public void SelectBest_TieBreakNewest()
    {
        var oldSeeded = new ReleaseCandidate<string>("old-seeded", new ReleaseEvaluation(false, null, 3, null), 50, DateTime.UtcNow.AddDays(-10));
        var newUnseeded = new ReleaseCandidate<string>("new-unseeded", new ReleaseEvaluation(false, null, 3, null), 0, DateTime.UtcNow);

        var best = ReleaseFilterPipeline.SelectBest([oldSeeded, newUnseeded], ReleaseTieBreak.Newest);

        Assert.Equal("new-unseeded", best!.Item);
    }

    [Fact]
    public void Describe_RendersPlainLanguage()
    {
        var rule = Rule(ReleaseFilterField.Title, ReleaseFilterOperator.NotContains, "MTL", ReleaseFilterAction.Reject, name: "no-mtl");

        Assert.Equal("Reject if Title does not contain 'MTL'", ReleaseFilterPipeline.Describe(rule));

        var scored = Rule(ReleaseFilterField.Seeders, ReleaseFilterOperator.GreaterThan, "10", ReleaseFilterAction.Score, score: 5);
        Assert.Equal("Score if Seeders > '10' (+5 pts)", ReleaseFilterPipeline.Describe(scored));
    }
}
