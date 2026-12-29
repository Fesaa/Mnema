using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json.Serialization;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.UI;

namespace Mnema.Models.GenericForms;

internal sealed record FormFieldSource
{
    public required string Name { get; init; }

    public required string Key { get; init; }

    /// <summary>
    /// Null for metadata
    /// </summary>
    public string? Field { get; init; }

    public required Type Type { get; init; }

    public required FormFieldAttribute Attribute { get; init; }

    public IEnumerable<FormValidatorAttribute> Validators { get; init; } = [];

    public object? Fallback { get; init; }

    public bool CamelCaseRows { get; init; } = true;
}

internal static class FormFieldFactory
{
    private const BindingFlags Statics = BindingFlags.Static | BindingFlags.NonPublic;

    private static readonly MethodInfo DropDownMethod = typeof(FormFieldFactory).GetMethod(nameof(DropDown), Statics)!;
    private static readonly MethodInfo MultiSelectMethod = typeof(FormFieldFactory).GetMethod(nameof(MultiSelect), Statics)!;

    public static List<FormFieldSource> SourcesOf(Type type, bool camelCase = true)
    {
        var sources = type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Select(property => (Property: property, Attribute: property.GetCustomAttribute<FormFieldAttribute>()))
            .Where(p => p.Attribute != null)
            .OrderBy(p => Depth(p.Property.DeclaringType!))
            .ThenBy(p => p.Property.MetadataToken)
            .Select(p =>
            {
                var field = p.Property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name
                            ?? (camelCase ? p.Property.Name.ToCamelCase() : p.Property.Name);

                return new FormFieldSource
                {
                    Name = p.Property.Name,
                    Key = p.Attribute!.Key ?? field,
                    Field = field,
                    Type = p.Property.PropertyType,
                    Attribute = p.Attribute,
                    Validators = p.Property.GetCustomAttributes<FormValidatorAttribute>(),
                    CamelCaseRows = camelCase,
                };
            })
            .ToList();

        return FormFieldOrder.Sort(sources, s => s.Name, s => s.Attribute);
    }

    public static List<FormFieldDefinition> CreateAll(IReadOnlyList<FormFieldSource> sources, Func<FormFieldSource, FormFieldDefinition> create)
    {
        var controls = new List<FormFieldDefinition>();
        var handledRows = new HashSet<string>();

        foreach (var source in sources)
        {
            var row = source.Attribute.Row;
            if (row == null)
            {
                controls.Add(create(source));
                continue;
            }

            if (!handledRows.Add(row)) continue;

            var inRow = sources.Where(s => s.Attribute.Row == row).ToList();
            if (inRow.Any(s => s.Attribute.Group != source.Attribute.Group))
                throw new InvalidOperationException($"All fields in row {row} need the same group");

            controls.Add(new FormFieldRow
            {
                GroupKey = source.Attribute.Group,
                Controls = inRow.Select(create).ToList(),
            });
        }

        return controls;
    }

    public static FormFieldDefinition Create(FormFieldSource source)
    {
        var attribute = source.Attribute;

        var validators = new FormValidatorsBuilder();
        foreach (var validator in source.Validators)
            validator.Apply(validators);

        var control = CreateControl(source) with
        {
            Key = source.Key,
            Validators = validators.Build(),
            GroupKey = attribute.Group,
            WikiLink = attribute.WikiLink,
            Advanced = attribute.Advanced,
            ForceSingle = attribute.ForceSingle,
            HideText = attribute.HideText,
            Hidden = attribute.Hidden,
            Component = attribute.Component,
        };

        return source.Field == null ? control : control with { Field = source.Field };
    }

    private static FormFieldDefinition CreateControl(FormFieldSource source)
    {
        var type = Nullable.GetUnderlyingType(source.Type) ?? source.Type;
        var itemType = ItemType(type);

        switch (source.Attribute)
        {
            case SelectFieldAttribute select:
                return Select(source, select.OptionsPrefix);
            case ArrayFieldAttribute array:
                return Array(source, itemType, array.Inline);
            case TextAreaFieldAttribute:
                Expect(source, type == typeof(string));
                return new TextAreaFieldDefinition { DefaultValue = Default(source, string.Empty) };
            case DirectoryFieldAttribute:
                Expect(source, type == typeof(string));
                NoDefault(source);
                return new DirectoryFieldDefinition();
            case MultiTextFieldAttribute:
                Expect(source, itemType == typeof(string));
                NoDefault(source);
                return new MultiTextFieldDefinition();
            case CheckBoxFieldAttribute:
                Expect(source, type == typeof(bool));
                return new CheckBoxFieldDefinition { DefaultValue = Default(source, false) };
        }

        if (type == typeof(string))
            return new TextFieldDefinition { DefaultValue = Default(source, string.Empty) };

        if (type == typeof(bool))
            return new SwitchFieldDefinition { DefaultValue = Default(source, false) };

        if (type == typeof(int))
            return new IntegerFieldDefinition { DefaultValue = Default<int?>(source, null) };

        if (type.IsEnum || itemType is { IsEnum: true })
            return Select(source, null);

        if (itemType == typeof(string))
        {
            NoDefault(source);
            return new CommaSeparatedValuesFieldDefinition();
        }

        if (itemType is { IsClass: true })
            return Array(source, itemType, false);

        throw Unsupported(source);
    }

    private static ArrayFieldDefinition Array(FormFieldSource source, Type? itemType, bool inline)
    {
        Expect(source, itemType != null);
        NoDefault(source);

        var rows = SourcesOf(itemType!, source.CamelCaseRows);
        if (rows.Count == 0)
            throw new InvalidOperationException($"{source.Name} is a list of {itemType!.Name}, which has no properties with a {nameof(FormFieldAttribute)}");

        return new ArrayFieldDefinition { Inline = inline, Controls = CreateAll(rows, Create) };
    }

    private static FormFieldDefinition Select(FormFieldSource source, string? optionsPrefix)
    {
        var itemType = ItemType(source.Type);
        if (itemType != null) NoDefault(source);

        var valueType = itemType ?? source.Type;
        var method = itemType == null ? DropDownMethod : MultiSelectMethod;

        return (FormFieldDefinition)method.MakeGenericMethod(valueType)
            .Invoke(null, BindingFlags.DoNotWrapExceptions, null, [source, optionsPrefix], null)!;
    }

    private static FormFieldDefinition DropDown<T>(FormFieldSource source, string? optionsPrefix)
    {
        return new DropDownFieldDefinition<T>(SelectValueType<T>(source))
        {
            Options = EnumOptions<T>(optionsPrefix),
            DefaultValue = Default<T?>(source, default),
        };
    }

    private static FormFieldDefinition MultiSelect<T>(FormFieldSource source, string? optionsPrefix)
    {
        return new MultiSelectFieldDefinition<T>(SelectValueType<T>(source))
        {
            Options = EnumOptions<T>(optionsPrefix),
        };
    }

    private static FieldValueType SelectValueType<T>(FormFieldSource source)
    {
        var type = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        if (type.IsEnum || type == typeof(int)) return FieldValueType.Integer;
        if (type == typeof(string)) return FieldValueType.String;

        throw Unsupported(source);
    }

    private static List<SelectOption<T>> EnumOptions<T>(string? prefix)
    {
        var type = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        return type.IsEnum ? ToOptions(Enum.GetValues(type).Cast<T>(), prefix) : [];
    }

    public static List<SelectOption<T>> ToOptions<T>(IEnumerable<T> values, string? prefix)
    {
        return values
            .Select(value => new SelectOption<T>(value!.ToString()!, value) { TranslationPrefix = prefix ?? string.Empty })
            .ToList();
    }

    private static T Default<T>(FormFieldSource source, T otherwise)
    {
        return (source.Attribute.DefaultValue ?? source.Fallback) switch
        {
            null => otherwise,
            T value => value,
            var value => throw new InvalidOperationException(
                $"The default of {source.Name} is a {value.GetType().Name}, expected a {source.Type.Name}"),
        };
    }

    private static void NoDefault(FormFieldSource source)
    {
        if (source.Attribute.DefaultValue != null)
            throw new InvalidOperationException($"{source.Name} has a default, which its control does not support");
    }

    private static void Expect(FormFieldSource source, bool supported)
    {
        if (!supported) throw Unsupported(source);
    }

    private static InvalidOperationException Unsupported(FormFieldSource source)
    {
        return new InvalidOperationException($"{source.Name} is a {source.Type}, which {source.Attribute.GetType().Name} does not support");
    }

    private static Type? ItemType(Type type)
    {
        if (type == typeof(string)) return null;

        return type.GetInterfaces().Prepend(type)
            .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            ?.GetGenericArguments()[0];
    }

    private static int Depth(Type type)
    {
        return type.BaseType == null ? 0 : Depth(type.BaseType) + 1;
    }
}
