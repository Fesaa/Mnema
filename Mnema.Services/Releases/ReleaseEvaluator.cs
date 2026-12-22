using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Mnema.API.Content.Parsing;
using Mnema.Common.Exceptions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.Services.Releases;

internal sealed class ReleaseSubject(IReleaseNameParser nameParser, string fileName, string releaseTitle, long fileSize)
{
    private readonly Lazy<ReleaseAttributes> _attributes = new(() => nameParser.ParseFile(fileName, releaseTitle));

    public string FileName => fileName;
    public string ReleaseTitle => releaseTitle;
    public long FileSize => fileSize;
    public ReleaseAttributes Attributes => _attributes.Value;
}

internal readonly record struct ReleaseEvaluation(ReleaseVerdict Verdict, int Score, string? RejectedBy = null);

/// <summary>
/// A <see cref="ReleaseProfile"/> with its rules prepared, so they can be checked against many files
/// </summary>
internal sealed class ReleaseEvaluator
{
    private const int MaxScore = 1_000_000;
    private const double BytesPerMegabyte = 1024 * 1024;

    private const RegexOptions MatchOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);

    private sealed record PreparedRule(ReleaseRule Rule, List<Func<ReleaseSubject, bool>> Conditions);

    private readonly int _minimumScore;
    private readonly int _upgradeUntilScore;
    private readonly List<PreparedRule> _rules;

    public bool UpgradesEnabled { get; }

    /// <exception cref="BadRequestException">If one of the rules is invalid</exception>
    public ReleaseEvaluator(ReleaseProfile? profile)
    {
        _minimumScore = profile?.MinimumScore ?? 0;
        _upgradeUntilScore = profile?.UpgradeUntilScore ?? 0;
        UpgradesEnabled = profile?.UpgradesEnabled ?? false;

        // Disabled rules are prepared as well, so they're also validated
        _rules = (profile?.Rules ?? [])
            .Select(Prepare)
            .Where(r => r.Rule.Enabled)
            .OrderByDescending(r => r.Rule.Action == RuleAction.Reject)
            .ToList();
    }

    public ReleaseEvaluation Evaluate(ReleaseSubject subject)
    {
        var score = 0;

        // Rules that reject come first
        foreach (var rule in MatchingRules(subject))
        {
            if (rule.Action == RuleAction.Reject)
                return new ReleaseEvaluation(ReleaseVerdict.Rejected, 0, rule.Name);

            score += rule.Score;
        }

        return new ReleaseEvaluation(score < _minimumScore ? ReleaseVerdict.BelowMinimum : ReleaseVerdict.Accepted, score);
    }

    /// <summary>
    /// Whether a file should replace the current one
    /// </summary>
    public bool IsUpgrade(ReleaseEvaluation evaluation, ReleaseEvaluation current)
    {
        if (!UpgradesEnabled || evaluation.Verdict != ReleaseVerdict.Accepted) return false;

        // Anything that is accepted is better than a file that should not be there
        if (current.Verdict == ReleaseVerdict.Rejected) return true;

        return current.Score < _upgradeUntilScore && evaluation.Score > current.Score;
    }

    public IEnumerable<ReleaseRule> MatchingRules(ReleaseSubject subject)
        => _rules.Where(r => r.Conditions.TrueForAll(matches => matches(subject))).Select(r => r.Rule);

    private static PreparedRule Prepare(ReleaseRule rule)
    {
        if (string.IsNullOrWhiteSpace(rule.Name))
            throw new BadRequestException("Every rule needs a name");
        if (!Enum.IsDefined(rule.Action))
            throw new BadRequestException($"{rule.Name}: Unknown action");
        if (rule.Conditions.Count == 0)
            throw new BadRequestException($"{rule.Name}: A rule needs at least one condition");
        if (rule.Score is < -MaxScore or > MaxScore)
            throw new BadRequestException($"{rule.Name}: The score has to be between {-MaxScore} and {MaxScore}");

        // The most expensive ones last, the others may already rule the file out
        var conditions = rule.Conditions
            .OrderBy(c => c.Operator == RuleOperator.Regex)
            .Select(c =>
            {
                var matches = Prepare(rule.Name, c);
                return c.Negate ? s => !matches(s) : matches;
            })
            .ToList();

        return new PreparedRule(rule, conditions);
    }

    private static Func<ReleaseSubject, bool> Prepare(string rule, RuleCondition condition)
    {
        return (condition.Field, condition.Operator) switch
        {
            (RuleField.FileSize, RuleOperator.Between) => MatchSize(rule, condition.Values),
            (RuleField.Source, RuleOperator.AnyOf) => MatchSource(rule, condition.Values),
            (RuleField.Group, RuleOperator.AnyOf) => MatchText(RuleField.Group, MatchWhole(RequireValues(rule, condition.Values))),
            (RuleField.Group, RuleOperator.Regex) => MatchText(RuleField.Group, MatchRegex(rule, condition.Values)),
            (RuleField.Name or RuleField.FileName or RuleField.ReleaseTitle, RuleOperator.Contains)
                => MatchText(condition.Field, MatchContains(RequireValues(rule, condition.Values))),
            (RuleField.Name or RuleField.FileName or RuleField.ReleaseTitle, RuleOperator.Regex)
                => MatchText(condition.Field, MatchRegex(rule, condition.Values)),
            _ => throw new BadRequestException($"{rule}: {condition.Operator} cannot be used with {condition.Field}"),
        };
    }

    private static Func<ReleaseSubject, bool> MatchText(RuleField field, Func<string, bool> matches)
    {
        return field switch
        {
            RuleField.Name => s => matches(s.FileName) || matches(s.ReleaseTitle),
            RuleField.FileName => s => matches(s.FileName),
            RuleField.ReleaseTitle => s => matches(s.ReleaseTitle),
            RuleField.Group => s => s.Attributes.Groups.Any(matches),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
        };
    }

    private static List<string> RequireValues(string rule, List<string> values)
    {
        if (values.Count == 0 || values.Any(string.IsNullOrWhiteSpace))
            throw new BadRequestException($"{rule}: Every condition needs a value, and none can be empty");

        return values;
    }

    private static Func<string, bool> MatchWhole(List<string> values)
    {
        var groups = values.Select(v => v.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return groups.Contains;
    }

    private static Func<string, bool> MatchContains(List<string> values)
        => text => values.Exists(v => text.Contains(v, StringComparison.OrdinalIgnoreCase));

    private static Func<string, bool> MatchRegex(string rule, List<string> values)
    {
        var regexes = RequireValues(rule, values).Select(v => ToRegex(rule, v)).ToList();
        return text => regexes.Exists(r => r.IsMatch(text));
    }

    private static Regex ToRegex(string rule, string pattern)
    {
        try
        {
            try
            {
                return new Regex(pattern, MatchOptions | RegexOptions.NonBacktracking, RegexTimeout);
            }
            catch (NotSupportedException)
            {
                // Lookarounds and backreferences need backtracking
                return new Regex(pattern, MatchOptions, RegexTimeout);
            }
        }
        catch (ArgumentException ex)
        {
            throw new BadRequestException($"{rule}: '{pattern}' is not a valid regex", ex);
        }
    }

    private static Func<ReleaseSubject, bool> MatchSource(string rule, List<string> values)
    {
        var sources = RequireValues(rule, values)
            .Select(v => Enum.TryParse<ReleaseSource>(v, true, out var source) && Enum.IsDefined(source)
                ? source
                : throw new BadRequestException($"{rule}: '{v}' is not a valid source"))
            .ToHashSet();

        return s => sources.Contains(s.Attributes.Source);
    }

    private static Func<ReleaseSubject, bool> MatchSize(string rule, List<string> values)
    {
        if (values.Count != 2 || values.TrueForAll(string.IsNullOrWhiteSpace))
            throw new BadRequestException($"{rule}: A file size needs a minimum, a maximum, or both");

        var minimum = ToBytes(rule, values[0]) ?? 0;
        var maximum = ToBytes(rule, values[1]) ?? double.MaxValue;
        if (minimum > maximum)
            throw new BadRequestException($"{rule}: The minimum file size is larger than the maximum");

        return s => s.FileSize > 0 && s.FileSize >= minimum && s.FileSize <= maximum;
    }

    private static double? ToBytes(string rule, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;

        if (!double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var megabytes))
            throw new BadRequestException($"{rule}: '{value}' is not a valid file size");

        return megabytes * BytesPerMegabyte;
    }
}
