using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Mnema.Common.Exceptions;
using Mnema.Common.Helpers;
using Mnema.Common.Localization;

namespace Mnema.Common;

public class MetadataBag : GenericBag<string>
{

    public static MetadataBag Empty { get; } = new();

    public IEnumerable<string> GetStrings(string key, IEnumerable<string>? fallback = null)
    {
        return TryGetValue(key, out var list) ? list : fallback ?? [];
    }

    internal string? GetString(string key, string? fallback = null)
    {
        if (TryGetValue(key, out var list) && list.Count > 0) return list[0];

        return string.IsNullOrEmpty(fallback) ? null : fallback;
    }

    internal TEnum GetRequiredEnum<TEnum>(string key) where TEnum : struct, Enum
    {
        var value = GetEnum<TEnum>(key);
        return value ?? throw new ArgumentException($"Required enum value '{key}' not found.");
    }

    internal TEnum? GetEnum<TEnum>(string key) where TEnum : struct
    {
        var value = GetString(key);
        if (string.IsNullOrEmpty(value))
            return null;

        return Enum.TryParse<TEnum>(value, true, out var result) ? result : default;
    }

    [return:NotNullIfNotNull(nameof(fallback))]
    internal string? GetStringOrDefault(string key, string? fallback)
    {
        var value = GetString(key);

        return string.IsNullOrEmpty(value) ? fallback : value;
    }

    internal bool GetBool(string key, bool fallback = false)
    {
        var value = GetString(key);

        return string.IsNullOrEmpty(value)
            ? fallback
            : value.Equals("true", StringComparison.InvariantCultureIgnoreCase);
    }

    internal Guid? GetGuid(string key)
    {
        var value = GetString(key);
        if (string.IsNullOrEmpty(value)) return null;

        return Guid.TryParse(value, out var result) ? result : null;
    }

    internal int? GetInt(string key)
    {
        var value = GetString(key);
        if (string.IsNullOrEmpty(value)) return null;

        return int.TryParse(value, out var result) ? result : null;
    }

    internal List<T> GetJsonArray<T>(string key)
    {
        if (!TryGetValue(key, out var list) || list.Count == 0) return [];

        var result = new List<T>(list.Count);

        foreach (var item in list)
        {
            if (string.IsNullOrEmpty(item)) continue;

            try
            {
                var parsed = JsonSerializer.Deserialize<T>(item);
                if (parsed is not null) result.Add(parsed);
            }
            catch (JsonException)
            {
                throw new ArgumentException($"Invalid JSON for key '{key}': {item}");
            }
        }

        return result;
    }

    internal void SetBool(string key, bool b)
    {
        SetValue(key, b ? "true" : "false");
    }

    internal void SetInt(string key, int i)
    {
        SetValue(key, i.ToString());
    }

    internal void SetEnum<TEnum>(string key, TEnum value) where TEnum : struct, Enum
    {
        SetValue(key, value.ToString());
    }

    internal void SetGuid(string key, Guid guid)
    {
        SetValue(key, guid.ToString());
    }

    internal void SetJsonArray<T>(string key, IEnumerable<T> values)
    {
        var serialized = values.Select(v => JsonSerializer.Serialize(v)).ToArray();
        SetValue(key, serialized);
    }

    public MetadataBag Copy()
    {
        var copy = new MetadataBag();
        foreach (var (key, value) in this)
            copy[key] = value.ToList();

        return copy;
    }

    public bool HasKey<T>(IMetadataKey<T> key) => ContainsKey(key.Key);

    public T GetKey<T>(IMetadataKey<T> key)
    {
        return key.Get(this);
    }

    public void SetKey<T>(IMetadataKey<T> key, T value)
    {
        key.Set(this, value);
    }

    public void SetIfNotPresent<T>(IMetadataKey<T> key, T value)
    {
        if (!ContainsKey(key.Key))
            SetKey(key, value);
    }

    /// <summary>
    /// Validates the values of the given keys, for keys that have rules (see <see cref="IMetadataKey.Validate"/>)
    /// </summary>
    /// <exception cref="BadRequestException">If any value is invalid, containing all errors</exception>
    public void Validate(params IMetadataKey[] keys)
    {
        var errors = keys
            .Select(k => k.Validate(this))
            .OfType<LocalizedText>()
            .ToList();

        if (errors.Count > 0)
            throw new BadRequestException(errors);
    }

    public T Increment<T>(IMetadataKey<T> key, T amount)
    where T : IAdditionOperators<T,T,T>
    {
        var value = GetKey(key);
        SetKey(key, value + amount);

        return GetKey(key);
    }
}

public class GenericBag<T> : Dictionary<string, IList<T>>
{
    public void SetValue(string key, params T[] value)
    {
        this[key] = value.ToList();
    }
}

public interface IMetadataKey
{
    string Key { get; }

    /// <summary>
    /// Checks the value in the bag, for keys that restrict what they accept. Nothing is checked when absent.
    /// </summary>
    /// <returns>An error message, or null if valid</returns>
    LocalizedText? Validate(MetadataBag bag);
}

public interface IMetadataKey<T> : IMetadataKey
{
    internal T Get(MetadataBag bag);
    internal void Set(MetadataBag bag, T value);
}

public static class MetadataKeys
{
    public static IMetadataKey<string> String(string key, string fallback = "")
    {
        return new MetadataKey<string>(key, m =>
        {
            var value = m.GetString(key);
            return string.IsNullOrEmpty(value) ? fallback : value;
        }, (m, value) => m.SetValue(key, value));
    }

    public static IMetadataKey<string?> OptionalString(string key, string? fallback = null)
    {
        return new MetadataKey<string?>(key,
            m => m.GetStringOrDefault(key, fallback),
            (m, value) =>
            {
                if (!string.IsNullOrEmpty(value))
                    m.SetValue(key, value);
                else
                    m.Remove(key);
            });
    }

    public static IMetadataKey<string?> DirectoryName(string key)
    {
        return new MetadataKey<string?>(key,
            m =>
            {
                var value = m.GetString(key)?.Trim();
                return string.IsNullOrEmpty(value) ? null : PathHelper.SanitizeSegment(value);
            },
            (m, value) =>
            {
                var error = ValidateDirectoryName(value);
                if (error != null) throw new ArgumentException(error.ToDefaultLanguage(), nameof(value));

                if (!string.IsNullOrWhiteSpace(value))
                    m.SetValue(key, value.Trim());
                else
                    m.Remove(key);
            },
            m => ValidateDirectoryName(m.GetString(key)));
    }

    private static LocalizedText? ValidateDirectoryName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;

        if (value.Contains('/') || value.Contains('\\'))
            return new LocalizedText("errors.directory-name.slashes");

        if (value.Trim() is "." or "..")
            return new LocalizedText("errors.directory-name.relative");

        return null;
    }

    public static IMetadataKey<bool> Bool(string key, bool fallback = false)
    {
        return new MetadataKey<bool>(key,
            m => m.GetBool(key, fallback),
            (m, value) => m.SetBool(key, value));
    }

    public static IMetadataKey<int> Int(string key, int? fallback = null)
    {
        return new MetadataKey<int>(key,
            m =>
            {
                var value = m.GetInt(key);
                if (value.HasValue) return value.Value;

                if (fallback.HasValue) return fallback.Value;

                throw new ArgumentException($"Required int value '{key}' not found.");
            },
            (m, value) => m.SetInt(key, value));
    }

    public static IMetadataKey<int?> OptionalInt(string key)
    {
        return new MetadataKey<int?>(key,
            m => m.GetInt(key),
            (m, value) =>
            {
                if (value.HasValue)
                    m.SetInt(key, value.Value);
                else
                    m.Remove(key);
            });
    }

    public static IMetadataKey<DateTime> DateTime(string key, DateTime? fallback = null)
    {
        return new MetadataKey<DateTime>(key,
            m =>
            {
                var value = m.GetString(key);
                if (string.IsNullOrEmpty(value))
                {
                    return fallback ?? throw new ArgumentException($"Required datetime value '{key}' not found.");
                }

                return System.DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            },
            (m, value) => m.SetValue(key, value.ToString("o", CultureInfo.InvariantCulture)));
    }

    public static IMetadataKey<TEnum> Enum<TEnum>(string key, TEnum? defaultValue = null) where TEnum : struct, Enum
    {
        return new MetadataKey<TEnum>(key,
            m => m.GetEnum<TEnum>(key) ?? defaultValue ?? throw new ArgumentException($"Required enum value '{key}' not found."),
            (m, value) => m.SetEnum(key, value));
    }

    public static IMetadataKey<TEnum?> OptionalEnum<TEnum>(string key) where TEnum : struct, Enum
    {
        return new MetadataKey<TEnum?>(key,
            m => m.GetEnum<TEnum>(key),
            (m, value) =>
            {
                if (value.HasValue)
                    m.SetEnum(key, value.Value);
                else
                    m.Remove(key);
            });
    }

    public static IMetadataKey<Guid?> OptionalGuid(string key)
    {
        return new MetadataKey<Guid?>(key,
            m => m.GetGuid(key),
            (m, value) =>
            {
                if (value.HasValue)
                    m.SetGuid(key, value.Value);
                else
                    m.Remove(key);
            });
    }

    public static IMetadataKey<IEnumerable<string>> Strings(string key, IEnumerable<string>? defaultValue = null)
    {
        return new MetadataKey<IEnumerable<string>>(key, m => m.GetStrings(key, defaultValue), (m, value) => m.SetValue(key, value.ToArray()));
    }

    public static IMetadataKey<IEnumerable<string>> CleanStrings(string key, IEnumerable<string>? defaultValue = null)
    {
        return new MetadataKey<IEnumerable<string>>(key,
            m => m.GetStrings(key, defaultValue)
                .Select(l => l.Trim())
                .Where(l => !string.IsNullOrEmpty(l)),
            (m, value) => m.SetValue(key, value.ToArray()));
    }

    public static IMetadataKey<List<int>> Ints(string key)
    {
        return new MetadataKey<List<int>>(key,
            m => m.GetStrings(key)
                .Select(v => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? (int?)i : null)
                .Where(i => i.HasValue)
                .Select(i => i!.Value)
                .ToList(),
            (m, value) => m.SetValue(key, value.Select(i => i.ToString(CultureInfo.InvariantCulture)).ToArray()));
    }

    public static IMetadataKey<List<T>> JsonArray<T>(string key, List<T>? fallback = null)
    {
        return new MetadataKey<List<T>>(key,
            m =>
            {
                var value = m.GetJsonArray<T>(key);
                return value.Count > 0 ? value : fallback ?? [];
            },
            (m, value) => m.SetJsonArray(key, value));
    }

    /// <summary>
    /// Stores the whole list as one JSON value
    /// </summary>
    public static IMetadataKey<List<T>> JsonList<T>(string key)
    {
        return new MetadataKey<List<T>>(key,
            m =>
            {
                var value = m.GetString(key);
                if (string.IsNullOrEmpty(value)) return [];

                try
                {
                    return JsonSerializer.Deserialize<List<T>>(value) ?? [];
                }
                catch (JsonException ex)
                {
                    throw new ArgumentException($"Invalid JSON for key '{key}': {value}", ex);
                }
            },
            (m, value) => m.SetValue(key, JsonSerializer.Serialize(value)));
    }

    public static IMetadataKey<Version?> Version(string key)
    {
        return new MetadataKey<Version?>(key,
            m =>
            {
                var value = m.GetString(key);
                if (string.IsNullOrEmpty(value)) return null;

                return System.Version.Parse(value);
            }, (m, value) => m.SetValue(key, value?.ToString() ?? string.Empty));
    }
}

internal sealed class MetadataKey<T>: IMetadataKey<T>
{
    public string Key { get; init; }
    private readonly Func<MetadataBag, T> _getter;
    private readonly Action<MetadataBag, T> _setter;

    private readonly Func<MetadataBag, LocalizedText?>? _validator;

    internal MetadataKey(string key, Func<MetadataBag, T> getter, Action<MetadataBag, T> setter,
        Func<MetadataBag, LocalizedText?>? validator = null)
    {
        Key = key;
        _getter = getter;
        _setter = setter;
        _validator = validator;
    }

    public LocalizedText? Validate(MetadataBag bag) => _validator?.Invoke(bag);

    public T Get(MetadataBag bag)
    {
        return _getter(bag);
    }

    public void Set(MetadataBag bag, T value)
    {
        _setter(bag, value);
    }
}
