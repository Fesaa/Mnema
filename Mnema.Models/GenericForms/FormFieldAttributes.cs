namespace Mnema.Models.GenericForms;

public sealed class SelectFieldAttribute(string? optionsPrefix = null) : FormFieldAttribute
{
    public string? OptionsPrefix { get; } = optionsPrefix;
}

public sealed class ArrayFieldAttribute : FormFieldAttribute
{
    public bool Inline { get; init; }
}

public sealed class TextAreaFieldAttribute : FormFieldAttribute;

public sealed class DirectoryFieldAttribute : FormFieldAttribute;

public sealed class MultiTextFieldAttribute : FormFieldAttribute;

public sealed class CheckBoxFieldAttribute : FormFieldAttribute;
