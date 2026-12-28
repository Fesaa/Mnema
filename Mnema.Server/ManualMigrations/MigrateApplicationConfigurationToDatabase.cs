#pragma warning disable CS0618
using System;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Data;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Database;
using Mnema.Models.Internal;

namespace Mnema.Server.ManualMigrations;

[ManualMigration("2026-12-27T12:00:00", nameof(MigrateApplicationConfigurationToDatabase), MigrationStage.AfterSeed)]
public class MigrateApplicationConfigurationToDatabase(ApplicationConfiguration applicationConfiguration, ISettingsService settingsService): IManualMigration
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await CopyIfDefault(ServerSettingKeys.Host, applicationConfiguration.Host, string.Empty, cancellationToken);
        await CopyIfDefault(ServerSettingKeys.DownloadDir, applicationConfiguration.DownloadDir, Seed.DefaultDownloadDir, cancellationToken);
    }

    private async Task CopyIfDefault(IMetadataKey<string> key, string? configured, string defaultValue, CancellationToken cancellationToken)
    {
        // Newer configuration files no longer have these values
        if (string.IsNullOrWhiteSpace(configured)) return;

        var current = await settingsService.GetSettingAsync(key, cancellationToken);
        if (!string.IsNullOrEmpty(current) && !current.Equals(defaultValue, StringComparison.OrdinalIgnoreCase)) return;

        await settingsService.SetSettingAsync(key, configured, cancellationToken);
    }
}
