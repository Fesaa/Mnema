using System;

namespace Mnema.Models.GenericForms;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public class FormFieldAttribute : Attribute
{
    public string? Key { get; init; }
    public string? Group { get; init; }
    public string? Row { get; init; }
    public string? WikiLink { get; init; }
    public bool Advanced { get; init; }
    public bool ForceSingle { get; init; }
    public bool HideText { get; init; }
    public bool Hidden { get; init; }
    public object? DefaultValue { get; init; }
    public string? Before { get; init; }
    public string? After { get; init; }

    /// <inheritdoc cref="Mnema.Models.DTOs.UI.FormFieldDefinition.Component"/>
    public string? Component { get; init; }
}
