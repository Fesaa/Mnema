using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mnema.Models.Internal;

public sealed class ImageUrlConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var url = reader.GetString();
        return ImageProxy.ToUpstream(url) ?? url;
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(ImageProxy.ToProxied(value));
    }
}
