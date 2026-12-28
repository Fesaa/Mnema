using System;
using System.Linq;
using System.Reflection;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Mnema.Models.Entities.Attributes;

namespace Mnema.Database.Extensions;

public static class ProtectedColumnModelBuilderExtensions
{
    public static void ApplyProtectedColumns(this ModelBuilder builder, IDataProtectionProvider provider)
    {
        var protector = new ProtectedStringConverter(provider.CreateProtector("Mnema.Database.ProtectedColumn"));

        foreach (var property in builder.Model.GetEntityTypes().SelectMany(e => e.GetProperties()))
        {
            if (property.PropertyInfo?.GetCustomAttribute<ProtectedColumnAttribute>() is null) continue;

            property.SetValueConverter(property.GetValueConverter() is { } conv ? conv.ComposeWith(protector) : protector);
            property.SetMaxLength(null);
        }
    }
}

public class ProtectedStringConverter(IDataProtector dataProtector): ValueConverter<string, string>(v => Protect(dataProtector, v), v => Unprotect(dataProtector, v))
{
    private const string Prefix = "enc:v1:";

    private static string Unprotect(IDataProtector dataProtector, string s)
    {
        if (s.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return dataProtector.Unprotect(s[Prefix.Length..]);
        }

        return s;
    }

    private static string Protect(IDataProtector dataProtector, string s)
    {
        if (s is "" or "{}") return s;

        return Prefix + dataProtector.Protect(s);
    }
}
