using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Mnema.Models.DTOs.UI;

namespace Mnema.Models.GenericForms;

public sealed class FormBuilder<T> where T : class
{
    private readonly string _key;
    private readonly string _descriptionKey;
    private readonly List<FormFieldSource> _sources = FormFieldFactory.SourcesOf(typeof(T));
    private readonly Dictionary<string, Func<FormFieldDefinition, FormFieldDefinition>> _options = [];
    private readonly List<FormFieldDefinition> _appended = [];

    internal FormBuilder(string key, string descriptionKey)
    {
        _key = key;
        _descriptionKey = descriptionKey;
    }

    /// <summary>
    /// Sets the options of a select or multi text
    /// </summary>
    public FormBuilder<T> Options<TOption>(Expression<Func<T, object?>> property, IEnumerable<SelectOption<TOption>> options)
    {
        _options[Find(property).Name] = control => control.WithOptions(options);
        return this;
    }

    /// <summary>
    /// Limits an enum to these values
    /// </summary>
    public FormBuilder<T> Options<TEnum>(Expression<Func<T, object?>> property, IEnumerable<TEnum> values) where TEnum : struct, Enum
    {
        var prefix = (Find(property).Attribute as SelectFieldAttribute)?.OptionsPrefix;
        return Options(property, FormFieldFactory.ToOptions(values, prefix));
    }

    /// <summary>
    /// Adds controls to the end of the form
    /// </summary>
    public FormBuilder<T> Append(params IEnumerable<FormFieldDefinition> controls)
    {
        _appended.AddRange(controls);
        return this;
    }

    public FormDefinition Build()
    {
        return new FormDefinition
        {
            Key = _key,
            DescriptionKey = _descriptionKey,
            Controls = [..FormFieldFactory.CreateAll(_sources, Create), .._appended],
        };
    }

    private FormFieldDefinition Create(FormFieldSource source)
    {
        var control = FormFieldFactory.Create(source);
        return _options.TryGetValue(source.Name, out var setOptions) ? setOptions(control) : control;
    }

    private FormFieldSource Find(Expression<Func<T, object?>> property)
    {
        // Value types are boxed
        var body = property.Body is UnaryExpression { NodeType: ExpressionType.Convert } convert ? convert.Operand : property.Body;
        var name = body is MemberExpression { Expression: ParameterExpression } member ? member.Member.Name : null;

        return _sources.FirstOrDefault(s => s.Name == name)
               ?? throw new ArgumentException($"{property} is not a field of the form", nameof(property));
    }
}
