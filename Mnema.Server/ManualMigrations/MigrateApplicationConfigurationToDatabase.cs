using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Data;
using Mnema.API.Settings;
using Mnema.Models.Internal;

namespace Mnema.Server.ManualMigrations;

// Never been active, not annotated on purpose: it would overwrite the host and download directory configured in the UI
public class MigrateApplicationConfigurationToDatabase(ApplicationConfiguration applicationConfiguration, ISettingsService settingsService): IManualMigration
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        #pragma warning disable CS0618
        await settingsService.SetSettingAsync(ServerSettingKeys.Host, applicationConfiguration.Host);
        await settingsService.SetSettingAsync(ServerSettingKeys.DownloadDir, applicationConfiguration.DownloadDir);
        #pragma warning restore CS0618
    }
}
