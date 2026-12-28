using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Mnema.Common;
using Mnema.Models.DTOs.UI;

namespace Mnema.Models.GenericForms;

public static class FormGenerator
{
    private static readonly MethodInfo SourceOfMethod =
        typeof(FormGenerator).GetMethod(nameof(SourceOf), BindingFlags.Static | BindingFlags.NonPublic)!;

    public static FormBuilder<T> For<T>(string? key = null) where T : class
    {
        var form = typeof(T).GetCustomAttribute<FormAttribute>();

        return new FormBuilder<T>(
            key ?? form?.Key ?? throw new InvalidOperationException($"{typeof(T).Name} has no {nameof(FormAttribute)}, and no key was given"),
            form?.DescriptionKey ?? string.Empty);
    }

    public static List<FormFieldDefinition> ForKeys(Type type)
    {
        var sources = type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Select(field => (Field: field, Attribute: field.GetCustomAttribute<FormFieldAttribute>()))
            .Where(f => f.Attribute != null)
            .OrderBy(f => f.Field.MetadataToken)
            .Select(f =>
            {
                var fieldType = f.Field.FieldType;
                if (!fieldType.IsGenericType || fieldType.GetGenericTypeDefinition() != typeof(IMetadataKey<>))
                    throw new InvalidOperationException($"{type.Name}.{f.Field.Name} is not a metadata key");

                return (FormFieldSource)SourceOfMethod.MakeGenericMethod(fieldType.GetGenericArguments()).Invoke(null,
                    [f.Field.Name, f.Field.GetValue(null), f.Attribute, f.Field.GetCustomAttributes<FormValidatorAttribute>()])!;
            })
            .ToList();

        return FormFieldFactory.CreateAll(FormFieldOrder.Sort(sources, s => s.Name, s => s.Attribute), FormFieldFactory.Create);
    }

    public static FormFieldDefinition Field<T>(IMetadataKey<T> key, FormFieldAttribute? attribute = null, params FormValidatorAttribute[] validators)
    {
        return FormFieldFactory.Create(SourceOf(key.Key, key, attribute ?? new FormFieldAttribute(), validators));
    }

    public static FormFieldDefinition WithOptions<T>(this FormFieldDefinition control, IEnumerable<SelectOption<T>> options)
    {
        return (control, options) switch
        {
            (DropDownFieldDefinition<T> dropDown, _) => dropDown with { Options = options.ToList() },
            (MultiSelectFieldDefinition<T> multiSelect, _) => multiSelect with { Options = options.ToList() },
            (MultiTextFieldDefinition multiText, IEnumerable<SelectOption<string>> texts) => multiText with { Options = texts.ToList() },
            _ => throw new InvalidOperationException($"{control.Key} is a {control.FieldType}, which can't have options of type {typeof(T).Name}"),
        };
    }

    private static FormFieldSource SourceOf<T>(string name, IMetadataKey<T> key, FormFieldAttribute attribute, IEnumerable<FormValidatorAttribute> validators)
    {
        return new FormFieldSource
        {
            Name = name,
            Key = attribute.Key == null
                ? key.Key
                : throw new InvalidOperationException($"{name} is metadata, its key can't be changed"),
            Type = typeof(T),
            Attribute = attribute,
            Validators = validators,
            Fallback = Fallback(key),
            CamelCaseRows = false,
        };
    }

    private static object? Fallback<T>(IMetadataKey<T> key)
    {
        try
        {
            return new MetadataBag().GetKey(key);
        }
        catch (ArgumentException)
        {
            // Keys without a fallback throw
            return null;
        }
    }
}
