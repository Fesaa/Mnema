using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Mnema.API;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.Services.ReleaseFiltering;

public sealed record CompiledRule(ReleaseFilterRule Rule, Func<ReleaseContext, bool> Matcher, string Description);
public sealed record ReleaseCandidate<T>(T Item, ReleaseEvaluation Evaluation, int? Seeders, DateTime ReleaseDateUtc);

public sealed class ReleaseFilterPipeline
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);

    private readonly ImmutableArray<CompiledRule> _rules;

    private ReleaseFilterPipeline(ImmutableArray<CompiledRule> rules)
    {
        _rules = rules;
    }

    public static ReleaseFilterPipeline Build(IEnumerable<ReleaseFilterRule> rules)
    {
        var compiled = rules
            .OrderBy(r => r.Order)
            .ThenBy(r => r.CreatedUtc)
            .Select(Compile)
            .ToImmutableArray();

        return new ReleaseFilterPipeline(compiled);
    }

    public ReleaseEvaluation Evaluate(ReleaseContext context)
    {
        var score = 0;

        foreach (var rule in _rules)
        {
            if (!rule.Matcher(context)) continue;

            if (rule.Rule.Action == ReleaseFilterAction.Reject)
            {
                return new ReleaseEvaluation(true, $"Rejected by rule '{rule.Rule.Name}' ({rule.Description})", score, rule.Rule.Id);
            }

            score += rule.Rule.Score;
        }

        return new ReleaseEvaluation(false, null, score, null);
    }

    public static ReleaseCandidate<T>? SelectBest<T>(IEnumerable<ReleaseCandidate<T>> candidates, ReleaseTieBreak tieBreak) where T : notnull
    {
        return candidates
            .OrderByDescending(c => c.Evaluation.Score)
            .ThenByDescending(c => tieBreak == ReleaseTieBreak.Seeders ? c.Seeders ?? -1 : c.ReleaseDateUtc.Ticks)
            .ThenByDescending(c => c.ReleaseDateUtc)
            .FirstOrDefault();
    }

    public static string Describe(ReleaseFilterRule rule)
    {
        var action = rule.Action == ReleaseFilterAction.Reject ? "Reject" : "Score";
        var score = rule.Action == ReleaseFilterAction.Score
            ? $" ({rule.Score:+#;-#;0} pts)"
            : string.Empty;

        return $"{action} if {rule.Field} {DescribeOperator(rule.Operator)} '{rule.Value}'{score}";
    }

    private static string DescribeOperator(ReleaseFilterOperator op) => op switch
    {
        ReleaseFilterOperator.Contains => "contains",
        ReleaseFilterOperator.NotContains => "does not contain",
        ReleaseFilterOperator.Equals => "equals",
        ReleaseFilterOperator.NotEquals => "does not equal",
        ReleaseFilterOperator.Regex => "matches regex",
        ReleaseFilterOperator.GreaterThan => ">",
        ReleaseFilterOperator.LessThan => "<",
        _ => op.ToString(),
    };

    private static CompiledRule Compile(ReleaseFilterRule rule)
    {
        var matcher = CompileMatcher(rule);
        return new CompiledRule(rule, matcher, Describe(rule));
    }

    private static Func<ReleaseContext, bool> CompileMatcher(ReleaseFilterRule rule)
    {
        var field = rule.Field;
        var op = rule.Operator;
        var value = rule.Value;

        if (!field.OperatorsFor().Contains(op))
            return _ => false;

        return field.Type() switch
        {
            ReleaseFilterFieldType.Text => CompileTextMatcher(field, op, value),
            ReleaseFilterFieldType.Number => CompileNumberMatcher(field, op, value),
            ReleaseFilterFieldType.Boolean => CompileBoolMatcher(field, op, value),
            _ => _ => false,
        };
    }

    private static Func<ReleaseContext, bool> CompileTextMatcher(ReleaseFilterField field, ReleaseFilterOperator op, string value)
    {
        Regex? regex = null;
        if (op == ReleaseFilterOperator.Regex)
        {
            try
            {
                regex = new Regex(value, RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant, RegexTimeout);
            }
            catch (RegexParseException)
            {
                return _ => false;
            }
        }

        return ctx => MatchText(GetText(field, ctx), op, value, regex);
    }

    private static bool MatchText(string? input, ReleaseFilterOperator op, string value, Regex? regex)
    {
        return op switch
        {
            ReleaseFilterOperator.Contains => input?.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0,
            ReleaseFilterOperator.NotContains => input is null || input.IndexOf(value, StringComparison.OrdinalIgnoreCase) < 0,
            ReleaseFilterOperator.Equals => string.Equals(input, value, StringComparison.OrdinalIgnoreCase),
            ReleaseFilterOperator.NotEquals => input is null || !string.Equals(input, value, StringComparison.OrdinalIgnoreCase),
            ReleaseFilterOperator.Regex => input is not null && regex!.IsMatch(input),
            _ => false,
        };
    }

    private static Func<ReleaseContext, bool> CompileNumberMatcher(ReleaseFilterField field, ReleaseFilterOperator op, string value)
    {
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var threshold))
            return _ => false;

        return ctx => MatchNumber(GetNumber(field, ctx), op, threshold);
    }

    private static bool MatchNumber(double? input, ReleaseFilterOperator op, double threshold)
    {
        return op switch
        {
            ReleaseFilterOperator.Equals => input.HasValue && Math.Abs(input.Value - threshold) < 0.0001,
            ReleaseFilterOperator.NotEquals => !input.HasValue || Math.Abs(input.Value - threshold) >= 0.0001,
            ReleaseFilterOperator.GreaterThan => input.HasValue && input.Value > threshold,
            ReleaseFilterOperator.LessThan => input.HasValue && input.Value < threshold,
            _ => false,
        };
    }

    private static Func<ReleaseContext, bool> CompileBoolMatcher(ReleaseFilterField field, ReleaseFilterOperator op, string value)
    {
        if (!bool.TryParse(value, out var expected))
            return _ => false;

        return ctx =>
        {
            var input = GetBool(field, ctx);
            return op switch
            {
                ReleaseFilterOperator.Equals => input.HasValue && input.Value == expected,
                ReleaseFilterOperator.NotEquals => !input.HasValue || input.Value != expected,
                _ => false,
            };
        };
    }

    private static string? GetText(ReleaseFilterField field, ReleaseContext ctx) => field switch
    {
        ReleaseFilterField.Title => ctx.Title,
        ReleaseFilterField.Description => ctx.Description,
        ReleaseFilterField.Category => ctx.Category,
        _ => null,
    };

    private static double? GetNumber(ReleaseFilterField field, ReleaseContext ctx) => field switch
    {
        ReleaseFilterField.SizeBytes => ctx.SizeBytes,
        ReleaseFilterField.Seeders => ctx.Seeders,
        ReleaseFilterField.AgeHours => ctx.AgeHours,
        _ => null,
    };

    private static bool? GetBool(ReleaseFilterField field, ReleaseContext ctx) => field switch
    {
        ReleaseFilterField.Trusted => ctx.Trusted,
        _ => null,
    };
}
