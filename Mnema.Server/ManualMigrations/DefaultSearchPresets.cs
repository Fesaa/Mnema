using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Data;
using Mnema.API.Settings;
using Mnema.Models.DTOs;

namespace Mnema.Server.ManualMigrations;

[ManualMigration("2026-12-27T16:39:00", nameof(DefaultSearchPresets), MigrationStage.AfterSeed)]
public class DefaultSearchPresets(ISettingsService settingsService): IManualMigration
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var searchPresets = await settingsService.GetSettingAsync(ServerSettingKeys.AutoSearchPresets, cancellationToken);
        if (searchPresets.Count > 0) return;

        searchPresets.Add(new AutoSearchPreset("Weekly K Manga", ["Weekly K Manga"]));
        searchPresets.Add(new AutoSearchPreset("Weekly Manga UP!", ["Weekly Manga UP!"]));
        searchPresets.Add(new AutoSearchPreset("Weekly Viz, ShonenJump and MangaPlus", ["Weekly Viz ShonenJump and MangaPlus"]));
        searchPresets.Add(new AutoSearchPreset("All Weekly", ["Weekly K Manga", "Weekly Manga UP!", "Weekly Viz ShonenJump and MangaPlus"]));
        searchPresets.Add(new AutoSearchPreset("Monthly", ["Monthly"]));

        await settingsService.SetSettingAsync(ServerSettingKeys.AutoSearchPresets, searchPresets, cancellationToken);
    }
}
