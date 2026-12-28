using System;

namespace Mnema.Models.GenericForms;

[AttributeUsage(AttributeTargets.Class)]
public sealed class FormAttribute(string key) : Attribute
{
    public string Key { get; } = key;
    public string DescriptionKey { get; init; } = string.Empty;
}
