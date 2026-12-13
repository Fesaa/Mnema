using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Settings;
using Mnema.Models.Internal;

namespace Mnema.Database.ManualMigrations;

public class MigrateApplicationConfigurationToDatabase: ManualMigration
{
    protected override string MigrationName => nameof(MigrateApplicationConfigurationToDatabase);
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MnemaDataContext ctx, ILogger logger)
    {
        var applicationConfiguration = serviceProvider.GetRequiredService<ApplicationConfiguration>();
        var settingsService = serviceProvider.GetRequiredService<ISettingsService>();

        #pragma warning disable CS0618
        await settingsService.SetSettingAsync(ServerSettingKeys.Host, applicationConfiguration.Host);
        await settingsService.SetSettingAsync(ServerSettingKeys.DownloadDir, applicationConfiguration.DownloadDir);
        #pragma warning restore CS0618
    }
}
