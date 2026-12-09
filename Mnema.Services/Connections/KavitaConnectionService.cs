using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;
using Mnema.Models.Internal;
using Mnema.Common.Helpers;
using Mnema.Integrations.Kavita;
using Mnema.Integrations.Kavita.Client.Models;

namespace Mnema.Services.Connections;

internal class KavitaConnectionService(
    ILogger<KavitaConnectionService> logger,
    ApplicationConfiguration applicationConfiguration,
    IKavitaApiClientFactory kavitaApiClientFactory
) : AbstractConnectionHandlerService
{
    private static readonly IMetadataKey<bool> AbortOnNoSeriesMatch = MetadataKeys.Bool(nameof(AbortOnNoSeriesMatch), true);

    public override List<ConnectionEvent> SupportedEvents { get; } = [ConnectionEvent.DownloadFinished];

    public override async Task CommunicateDownloadFinished(Connection connection, DownloadInfo info)
    {
        var kavitaApiClient = await kavitaApiClientFactory.Create();
        if (kavitaApiClient is null)
        {
            logger.LogWarning("No kavita configured, skipping event");
            return;
        }

        var baseDir = KavitaPathMapper.ToKavita(applicationConfiguration.FullPath(info.DownloadDir), kavitaApiClient.Metadata.GetKey(KavitaConfigurationProvider.PathMappings));

        if (baseDir.Contains(".."))
        {
            logger.LogWarning("Skipping scan request for {BaseDir} as Kavita will reject the request", baseDir);
            return;
        }

        logger.LogDebug("Sending ScanFolder request for {BaseDir} for connection {ConnectId}", baseDir, connection.Id);

        var dto = new ScanFolderDto
        {
            ApiKey = kavitaApiClient.AuthenticationAuthKey,
            FolderPath = baseDir,
            AbortOnNoSeriesMatch = connection.Metadata.GetKey(AbortOnNoSeriesMatch)
        };

        await kavitaApiClient.ScanFolderAsync(dto);
    }

    public override Task<List<FormFieldDefinition>> GetConfigurationFormControls(CancellationToken cancellationToken)
    {
        return Task.FromResult<List<FormFieldDefinition>>([
            new SwitchFieldDefinition
            {
                Key = AbortOnNoSeriesMatch.Key,
            },
        ]);
    }
}
