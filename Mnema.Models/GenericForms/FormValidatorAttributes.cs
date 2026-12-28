using System;
using System.Diagnostics.CodeAnalysis;
using Mnema.Models.DTOs.UI;

namespace Mnema.Models.GenericForms;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public abstract class FormValidatorAttribute : Attribute
{
    public abstract void Apply(FormValidatorsBuilder builder);
}

/// <inheritdoc cref="FormValidatorsBuilder.WithRequired"/>
public sealed class FormRequiredAttribute : FormValidatorAttribute
{
    public override void Apply(FormValidatorsBuilder builder) => builder.WithRequired();
}

/// <inheritdoc cref="FormValidatorsBuilder.WithNotEmpty"/>
public sealed class FormNotEmptyAttribute : FormValidatorAttribute
{
    public override void Apply(FormValidatorsBuilder builder) => builder.WithNotEmpty();
}

public sealed class FormLengthAttribute(int min, int max) : FormValidatorAttribute
{
    public override void Apply(FormValidatorsBuilder builder) => builder.WithMinLength(min).WithMaxLength(max);
}

public sealed class FormMinLengthAttribute(int length) : FormValidatorAttribute
{
    public override void Apply(FormValidatorsBuilder builder) => builder.WithMinLength(length);
}

public sealed class FormMaxLengthAttribute(int length) : FormValidatorAttribute
{
    public override void Apply(FormValidatorsBuilder builder) => builder.WithMaxLength(length);
}

public sealed class FormMinAttribute(int min) : FormValidatorAttribute
{
    public override void Apply(FormValidatorsBuilder builder) => builder.WithMin(min);
}

public sealed class FormMaxAttribute(int max) : FormValidatorAttribute
{
    public override void Apply(FormValidatorsBuilder builder) => builder.WithMax(max);
}

public sealed class FormPatternAttribute([StringSyntax(StringSyntaxAttribute.Regex)] string pattern) : FormValidatorAttribute
{
    public override void Apply(FormValidatorsBuilder builder) => builder.WithPattern(pattern);
}

public sealed class FormStartsWithAttribute(string prefix) : FormValidatorAttribute
{
    public override void Apply(FormValidatorsBuilder builder) => builder.WithStartsWith(prefix);
}

public sealed class FormIsUrlAttribute : FormValidatorAttribute
{
    public override void Apply(FormValidatorsBuilder builder) => builder.WithIsUrl();
}

/// <param name="urlPath">Endpoint to call, without the api prefix. I.e. Preferences/valid-chapter-format</param>
public sealed class FormServerValidationAttribute(string urlPath) : FormValidatorAttribute
{
    public override void Apply(FormValidatorsBuilder builder) => builder.WithServerSideValidation(urlPath);
}
