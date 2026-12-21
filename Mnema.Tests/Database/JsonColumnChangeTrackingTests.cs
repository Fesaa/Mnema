using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Mnema.Database;
using Mnema.API.Monitoring;
using Mnema.Common;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Xunit.Abstractions;

namespace Mnema.Tests.Database;

public class JsonColumnChangeTrackingTests(ITestOutputHelper testOutputHelper) : DatabaseTests(testOutputHelper)
{
    private static readonly IMetadataKey<string> TestKey = MetadataKeys.String("test-key");

    [Fact]
    public async Task LoadedEntity_WithoutChanges_StaysUnchanged()
    {
        var (_, context, _) = await CreateDatabase();
        var id = await SeedSeries(context, "initial");

        var series = await context.MonitoredSeries.SingleAsync(s => s.Id == id);
        context.ChangeTracker.DetectChanges();

        Assert.Equal(EntityState.Unchanged, context.Entry(series).State);
    }

    [Fact]
    public async Task InPlaceMutationOfJsonColumn_IsDetectedAndSaved()
    {
        var (_, context, _) = await CreateDatabase();
        var id = await SeedSeries(context, "initial");

        var series = await context.MonitoredSeries.SingleAsync(s => s.Id == id);
        series.Metadata.SetKey(TestKey, "changed");
        context.ChangeTracker.DetectChanges();

        Assert.Equal(EntityState.Modified, context.Entry(series).State);
        Assert.True(context.Entry(series).Property(s => s.Metadata).IsModified);

        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var reloaded = await context.MonitoredSeries.AsNoTracking().SingleAsync(s => s.Id == id);
        Assert.Equal("changed", reloaded.Metadata.GetKey(TestKey));
    }

    [Fact]
    public async Task GetAllUntracked_DoesNotTrackSeriesOrChapters()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        await SeedSeries(context, "initial");

        var series = await unitOfWork.MonitoredSeriesRepository.GetAllUntracked(MonitoredSeriesIncludes.Chapters);

        Assert.Single(series);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    private static async Task<Guid> SeedSeries(SqliteMnemaDataContext context, string metadataValue)
    {
        var series = new MonitoredSeries
        {
            Id = Guid.NewGuid(),
            Title = "Spice and Wolf",
            Summary = string.Empty,
            BaseDir = "/base",
            Provider = Provider.Nyaa,
            ExternalId = string.Empty,
            HardcoverId = string.Empty,
            MangaBakaId = string.Empty,
            TitleOverride = string.Empty,
            Metadata = new MetadataBag(),
        };
        series.Metadata.SetKey(TestKey, metadataValue);

        context.MonitoredSeries.Add(series);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        return series.Id;
    }
}
