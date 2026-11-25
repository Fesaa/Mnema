using System.Collections.Generic;
using System.Linq;

namespace Mnema.Models.Enums;

/// <summary>
///     The release attribute a <see cref="ReleaseFilterOperator"/> is evaluated against.
///     The available operators per field are derived from its <see cref="ReleaseFilterFieldType"/>.
/// </summary>
public enum ReleaseFilterField
{
    Title = 0,
    Description = 1,
    Category = 2,
    SizeBytes = 3,
    Seeders = 4,
    AgeHours = 5,
    Trusted = 6,
}

public enum ReleaseFilterFieldType
{
    Text = 0,
    Number = 1,
    Boolean = 2,
}

public static class ReleaseFilterFieldExtensions
{
    public static ReleaseFilterFieldType Type(this ReleaseFilterField field) => field switch
    {
        ReleaseFilterField.Title => ReleaseFilterFieldType.Text,
        ReleaseFilterField.Description => ReleaseFilterFieldType.Text,
        ReleaseFilterField.Category => ReleaseFilterFieldType.Text,
        ReleaseFilterField.SizeBytes => ReleaseFilterFieldType.Number,
        ReleaseFilterField.Seeders => ReleaseFilterFieldType.Number,
        ReleaseFilterField.AgeHours => ReleaseFilterFieldType.Number,
        ReleaseFilterField.Trusted => ReleaseFilterFieldType.Boolean,
        _ => ReleaseFilterFieldType.Text,
    };

    public static IReadOnlyList<ReleaseFilterOperator> OperatorsFor(this ReleaseFilterField field) => field.Type() switch
    {
        ReleaseFilterFieldType.Text =>
            [ReleaseFilterOperator.Contains, ReleaseFilterOperator.NotContains, ReleaseFilterOperator.Equals,
                ReleaseFilterOperator.NotEquals, ReleaseFilterOperator.Regex],
        ReleaseFilterFieldType.Number =>
            [ReleaseFilterOperator.Equals, ReleaseFilterOperator.NotEquals, ReleaseFilterOperator.GreaterThan,
                ReleaseFilterOperator.LessThan],
        ReleaseFilterFieldType.Boolean =>
            [ReleaseFilterOperator.Equals, ReleaseFilterOperator.NotEquals],
        _ => [],
    };

    public static IReadOnlyList<ReleaseFilterField> AllFields => System.Enum.GetValues<ReleaseFilterField>().ToList();
}
