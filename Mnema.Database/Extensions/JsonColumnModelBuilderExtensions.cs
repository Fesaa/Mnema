using System;
using System.Buffers;
using System.IO;
using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Mnema.Models.Entities.Attributes;

namespace Mnema.Database.Extensions;

internal static class JsonColumnModelBuilderExtensions
{
    public static void ApplyJsonColumns(this ModelBuilder modelBuilder, JsonSerializerOptions? jsonOptions = null)
    {
        var nullabilityContext = new NullabilityInfoContext();

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var clrProperty in entityType.ClrType.GetProperties())
            {
                var attr = clrProperty.GetCustomAttribute<JsonColumnAttribute>();
                if (attr is null) continue;

                var propertyType = clrProperty.PropertyType;

                var converter = (ValueConverter)Activator.CreateInstance(
                    typeof(JsonValueConverter<>).MakeGenericType(propertyType), jsonOptions)!;

                var comparer = (ValueComparer)Activator.CreateInstance(
                    typeof(JsonValueComparer<>).MakeGenericType(propertyType), jsonOptions)!;

                var propertyBuilder = modelBuilder.Entity(entityType.ClrType).Property(clrProperty.Name);

                propertyBuilder.HasConversion(converter);
                propertyBuilder.Metadata.SetValueComparer(comparer);
                propertyBuilder.HasColumnType(attr.ColumnType);


                if (!IsNullable(clrProperty, nullabilityContext) && propertyType.GetConstructor(Type.EmptyTypes) != null)
                {
                    var defaultValue = Activator.CreateInstance(propertyType);
                    propertyBuilder.HasDefaultValue(defaultValue);
                }
            }
        }
    }

    private static bool IsNullable(PropertyInfo property, NullabilityInfoContext context)
    {
        if (Nullable.GetUnderlyingType(property.PropertyType) != null)
            return true;

        if (property.PropertyType.IsValueType)
            return false;

        var info = context.Create(property);
        return info.WriteState is NullabilityState.Nullable || info.ReadState is NullabilityState.Nullable;
    }
}


internal class JsonValueConverter<T>(JsonSerializerOptions? options = null) : ValueConverter<T, string>(
    v => JsonSerializer.Serialize(v, options),
    v => JsonSerializer.Deserialize<T>(v, options)!);

internal class JsonValueComparer<T>(JsonSerializerOptions? options = null) : ValueComparer<T>(
    (l, r) => JsonColumnComparison.AreEqual(l, r, options),
    v => JsonColumnComparison.GetHashCode(v, options),
    v => JsonColumnComparison.Snapshot(v, options));

internal static class JsonColumnComparison
{
    /// <summary>
    /// Buffers that grew past this are dropped after use, so one large value doesn't pin memory on a thread
    /// </summary>
    private const int MaxRetainedBufferSize = 64 * 1024;

    [ThreadStatic] private static ArrayBufferWriter<byte>? _left;
    [ThreadStatic] private static ArrayBufferWriter<byte>? _right;
    [ThreadStatic] private static Utf8JsonWriter? _writer;

    public static bool AreEqual<T>(T? left, T? right, JsonSerializerOptions? options)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left is null || right is null) return false;

        var leftBuffer = Write(ref _left, left, options);
        var rightBuffer = Write(ref _right, right, options);
        try
        {
            return leftBuffer.WrittenSpan.SequenceEqual(rightBuffer.WrittenSpan);
        }
        finally
        {
            Release(ref _left);
            Release(ref _right);
        }
    }

    public static int GetHashCode<T>(T? value, JsonSerializerOptions? options)
    {
        if (value is null) return 0;

        var buffer = Write(ref _left, value, options);
        try
        {
            var hash = new HashCode();
            hash.AddBytes(buffer.WrittenSpan);
            return hash.ToHashCode();
        }
        finally
        {
            Release(ref _left);
        }
    }

    public static T Snapshot<T>(T? value, JsonSerializerOptions? options)
    {
        if (value is null) return default!;

        var buffer = Write(ref _left, value, options);
        try
        {
            return JsonSerializer.Deserialize<T>(buffer.WrittenSpan, options)!;
        }
        finally
        {
            Release(ref _left);
        }
    }

    private static ArrayBufferWriter<byte> Write<T>(ref ArrayBufferWriter<byte>? buffer, T value, JsonSerializerOptions? options)
    {
        buffer ??= new ArrayBufferWriter<byte>();
        buffer.ResetWrittenCount();

        var writer = _writer ??= new Utf8JsonWriter(buffer);
        writer.Reset(buffer);
        JsonSerializer.Serialize(writer, value, options);
        writer.Flush();

        return buffer;
    }

    private static void Release(ref ArrayBufferWriter<byte>? buffer)
    {
        if (buffer is { Capacity: > MaxRetainedBufferSize })
            buffer = null;

        // The writer keeps a reference to the last buffer it wrote to
        _writer?.Reset(Stream.Null);
    }
}
