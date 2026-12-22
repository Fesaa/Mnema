using System.Collections.Generic;
using System.Linq;
using Mnema.Common.Exceptions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Services.Parsing;
using Mnema.Services.Releases;

namespace Mnema.Tests.Services.Releases;

public class ReleaseEvaluatorTests
{
    private const long Megabyte = 1024 * 1024;

    [Theory]
    [InlineData("Series v01 (Digital-Compilation) (Oak-JXL).cbz", ReleaseVerdict.Rejected, 0)]
    [InlineData("Series v01 (Digital-Compilation) (Oak).cbz", ReleaseVerdict.Accepted, 10)]
    [InlineData("Series v01 (2026) (Digital) (Ushi).cbz", ReleaseVerdict.Accepted, 100)]
    [InlineData("Series v01 (Digital-Compilation) (Nobody).cbz", ReleaseVerdict.BelowMinimum, -20)]
    [InlineData("Series v01.cbz", ReleaseVerdict.Accepted, 0)]
    public void SumsMatchingRules(string fileName, ReleaseVerdict verdict, int score)
    {
        var evaluation = Evaluate(fileName, "Series",
            Rule(100, Condition(RuleField.Group, RuleOperator.AnyOf, "1r0n", "Rillant", "ushi")),
            Rule(-20, Condition(RuleField.Source, RuleOperator.AnyOf, "DigitalCompilation")),
            Rule(30, Condition(RuleField.Group, RuleOperator.AnyOf, "Oak")),
            Reject(Condition(RuleField.Name, RuleOperator.Contains, "JXL", "JPEG-XL")));

        Assert.Equal((verdict, score), (evaluation.Verdict, evaluation.Score));
    }

    [Theory]
    // Names match whole
    [InlineData("a (kaOak).cbz", "", RuleField.Group, RuleOperator.AnyOf, "Oak", false)]
    [InlineData("a (kaOak).cbz", "", RuleField.Group, RuleOperator.Regex, "oak$", true)]
    // The title fills in what the file name leaves out
    [InlineData("a v01.cbz", "a v01 (Oak)", RuleField.Group, RuleOperator.AnyOf, "Oak", true)]
    [InlineData("a v01.cbz", "a v01 [JPEG-XL]", RuleField.Name, RuleOperator.Contains, "jpeg-xl", true)]
    [InlineData("a v01.cbz", "a v01 [JPEG-XL]", RuleField.FileName, RuleOperator.Contains, "jpeg-xl", false)]
    [InlineData("a v01.cbz", "a v01 [JPEG-XL]", RuleField.ReleaseTitle, RuleOperator.Regex, @"\[jpeg", true)]
    // Needs a regex that can backtrack
    [InlineData("a (MTL).cbz", "", RuleField.Name, RuleOperator.Regex, @"(?<=\()MTL", true)]
    public void MatchesFields(string fileName, string title, RuleField field, RuleOperator op, string value, bool matches)
    {
        var condition = Condition(field, op, value);
        Assert.Equal(matches ? 1 : 0, Evaluate(fileName, title, Rule(1, condition)).Score);

        condition.Negate = true;
        Assert.Equal(matches ? 0 : 1, Evaluate(fileName, title, Rule(1, condition)).Score);
    }

    [Fact]
    public void EveryConditionHasToMatch()
    {
        var rule = Rule(1, Condition(RuleField.Group, RuleOperator.AnyOf, "Oak"), Condition(RuleField.Name, RuleOperator.Contains, "v01"));

        Assert.Equal(1, Evaluate("a v01 (Oak).cbz", "", rule).Score);
        Assert.Equal(0, Evaluate("a v02 (Oak).cbz", "", rule).Score);
    }

    [Fact]
    public void DisabledRules_AreIgnored()
    {
        var rule = Reject(Condition(RuleField.Name, RuleOperator.Contains, "a"));
        rule.Enabled = false;

        Assert.Equal(ReleaseVerdict.Accepted, Evaluate("a.cbz", "", rule).Verdict);
    }

    [Theory]
    [InlineData("", "20", 20, true)]
    [InlineData("", "20", 21, false)]
    [InlineData("0.5", "", 1, true)]
    [InlineData("10", "20", 5, false)]
    // Unknown
    [InlineData("0", "20", 0, false)]
    public void MatchesFileSize(string minimum, string maximum, int megabytes, bool matches)
    {
        var rule = Rule(1, Condition(RuleField.FileSize, RuleOperator.Between, minimum, maximum));

        Assert.Equal(matches ? 1 : 0, Evaluate("a.cbz", "", megabytes * Megabyte, rule).Score);
    }

    [Theory]
    [InlineData(RuleField.Name, RuleOperator.Regex, "(")]
    [InlineData(RuleField.Name, RuleOperator.Contains, " ")]
    [InlineData(RuleField.Name, RuleOperator.AnyOf, "a")]
    [InlineData(RuleField.Source, RuleOperator.AnyOf, "Paper")]
    [InlineData(RuleField.FileSize, RuleOperator.Between, "1")]
    [InlineData(RuleField.FileSize, RuleOperator.Between, "2", "1")]
    [InlineData(RuleField.FileSize, RuleOperator.Between, "a", "")]
    public void InvalidConditions_Throw(RuleField field, RuleOperator op, params string[] values)
    {
        var rule = Rule(1, Condition(field, op, values));
        rule.Enabled = false;

        Assert.Throws<BadRequestException>(() => Evaluate("a", "", rule));
    }

    [Fact]
    public void RuleWithoutConditions_Throws()
    {
        Assert.Throws<BadRequestException>(() => Evaluate("a", "", Rule(1)));
    }

    private static ReleaseEvaluation Evaluate(string fileName, string title, params ReleaseRule[] rules)
        => Evaluate(fileName, title, 0, rules);

    private static ReleaseEvaluation Evaluate(string fileName, string title, long fileSize, params ReleaseRule[] rules)
        => new ReleaseEvaluator(new ReleaseProfile { Name = "Test", Rules = rules.ToList() })
            .Evaluate(new ReleaseSubject(new ReleaseNameParser(), fileName, title, fileSize));

    private static ReleaseRule Rule(int score, params RuleCondition[] conditions)
        => new() { Name = "Rule", Score = score, Conditions = conditions.ToList() };

    private static ReleaseRule Reject(params RuleCondition[] conditions)
        => new() { Name = "Rule", Action = RuleAction.Reject, Conditions = conditions.ToList() };

    private static RuleCondition Condition(RuleField field, RuleOperator op, params string[] values)
        => new() { Field = field, Operator = op, Values = new List<string>(values) };
}
