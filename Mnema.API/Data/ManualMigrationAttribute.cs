using System;
using System.Globalization;

namespace Mnema.API.Data;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ManualMigrationAttribute(string order, string name, MigrationStage stage): Attribute
{
    public DateTime Order { get; } = DateTime.Parse(order, CultureInfo.InvariantCulture);
    public string Name { get; } = name;
    public MigrationStage Stage { get; } = stage;
}
