using System;
using System.Collections.Generic;
using System.Linq;
using Mnema.Common;

namespace Mnema.Models.DTOs.UI;

public static class FormFieldDefinitions
{
    public static DropDownFieldDefinition<TEnum> EnumMetadataDropDown<TEnum>(IMetadataKey<TEnum> key, string translationPrefix)
        where TEnum : struct, Enum
    {
        return new DropDownFieldDefinition<TEnum>(FieldValueType.Integer)
        {
            Key = key.Key,
            Options = Enum.GetValues<TEnum>()
                .Select(f => new SelectOption<TEnum>(f.ToString(), f)
                {
                    TranslationPrefix = translationPrefix
                })
                .ToList(),
        };
    }

    public static DropDownFieldDefinition<TEnum> EnumDropDown<TEnum>(string field, string translationPrefix)
        where TEnum : struct, Enum
    {
        return EnumDropDown(field, translationPrefix, Enum.GetValues<TEnum>());
    }

    public static DropDownFieldDefinition<TEnum> EnumDropDown<TEnum>(string field, string translationPrefix, IEnumerable<TEnum> options)
        where TEnum : struct, Enum
    {
        return new DropDownFieldDefinition<TEnum>(FieldValueType.Integer)
        {
            Field = field,
            Options = options
                .Select(f => new SelectOption<TEnum>(f.ToString(), f)
                {
                    TranslationPrefix = translationPrefix
                })
                .ToList(),
        };
    }

    public static MultiSelectFieldDefinition<TEnum> EnumMultiSelect<TEnum>(string field, string translationPrefix)
        where TEnum : struct, Enum
    {
        return EnumMultiSelect(field, translationPrefix, Enum.GetValues<TEnum>());
    }

    public static MultiSelectFieldDefinition<TEnum> EnumMultiSelect<TEnum>(string field, string translationPrefix,
        IEnumerable<TEnum> options)
        where TEnum : struct, Enum
    {
        return new MultiSelectFieldDefinition<TEnum>(FieldValueType.Integer)
        {
            Field = field,
            Options = options
                .Select(f => new SelectOption<TEnum>(f.ToString(), f)
                {
                    TranslationPrefix = translationPrefix
                })
                .ToList(),
        };
    }
}
