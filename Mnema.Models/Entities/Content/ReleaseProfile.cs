using System;
using System.Collections.Generic;
using Mnema.Models.Entities.Attributes;
using Mnema.Models.Entities.Interfaces;

namespace Mnema.Models.Entities.Content;

public class ReleaseProfile: IDatabaseEntity
{
    public Guid Id { get; set; }

    public required string Name { get; set; }

    public bool IsDefault { get; set; }

    public int MinimumScore { get; set; }
    public bool UpgradesEnabled { get; set; }
    public int UpgradeUntilScore { get; set; }

    [JsonColumn]
    public List<ReleaseRule> Rules { get; set; } = [];
}

public class ReleaseRule
{
    public required string Name { get; set; }
    public bool Enabled { get; set; } = true;

    public List<RuleCondition> Conditions { get; set; } = [];

    public RuleAction Action { get; set; }
    public int Score { get; set; }
}

public class RuleCondition
{
    public RuleField Field { get; set; }
    public RuleOperator Operator { get; set; }

    public List<string> Values { get; set; } = [];

    public bool Negate { get; set; }
}

public enum RuleAction
{
    Score = 0,
    Reject = 1,
}

public enum RuleField
{
    Name = 0,
    FileName = 1,
    ReleaseTitle = 2,
    Group = 3,
    Source = 4,
    FileSize = 5,
}

public enum RuleOperator
{
    Contains = 0,
    Regex = 1,
    AnyOf = 2,
    Between = 3,
}
