using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mnema.Integrations.Kavita.Client;

namespace Mnema.Integrations.Kavita;

internal sealed class KavitaClient(HttpClient httpClient, string baseUrl)
{
    public LibraryClient Library { get; } = new(httpClient) { BaseUrl = baseUrl };
    public SeriesClient Series { get; } = new(httpClient) { BaseUrl = baseUrl };
    public ServerClient Server { get; } = new(httpClient) { BaseUrl = baseUrl };

    // Loaded by jsonSerializerSettingsTransformationMethod in nswag.json
    internal static JsonSerializerOptions ConfigureJson(JsonSerializerOptions settings)
    {
        settings.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        return settings;
    }
}
