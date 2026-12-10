using System;

namespace Mnema.Models.Entities.Attributes;

[AttributeUsage(AttributeTargets.Property)]
public class JsonColumnAttribute : Attribute
{
    public string ColumnType { get; set; } = "TEXT";
}
