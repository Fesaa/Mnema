using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JetBrains.Annotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Content.Providers;
using Mnema.API.Data;
using Mnema.API.Metrics;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Database;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities;
using Mnema.Models.Enums;
using Mnema.Providers.Repositories.TappyToon;
using Mnema.Services;
using Mnema.Tests.Common;
using NSubstitute;
using Xunit.Abstractions;

namespace Mnema.Tests.Services;

[TestSubject(typeof(SearchService))]
public class SearchServiceTests(ITestOutputHelper testOutputHelper) : DatabaseTests(testOutputHelper)
{
    [Fact]
    public async Task SearchReleases_KeepsSettingsSavedByTheProvider()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var settings = new ProviderSettings { Provider = Provider.TappyToon };
        settings.Settings.SetKey(TappyToonSession.SessionCookie, "old");
        settings.Settings.SetKey(ProviderSettings.ConsecutiveFailures, 2);
        context.ProviderSettings.Add(settings);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        // The provider saves with its own context
        var options = new DbContextOptionsBuilder<SqliteMnemaDataContext>().UseSqlite(context.Database.GetDbConnection()).UseApplicationServiceProvider(ContextServices).Options;
        var repository = Substitute.For<IContentRepository>();
        repository.GetRecentlyUpdated(Arg.Any<CancellationToken>()).Returns(async _ =>
        {
            await using var otherContext = new SqliteMnemaDataContext(options);
            var other = await otherContext.ProviderSettings.SingleAsync();
            other.Settings.SetKey(TappyToonSession.SessionCookie, "renewed");
            await otherContext.SaveChangesAsync();

            return (IList<FeedRelease>)new List<FeedRelease>();
        });

        await using var provider = new ServiceCollection()
            .AddKeyedSingleton(Provider.TappyToon, repository)
            .BuildServiceProvider();

        var service = new SearchService(Substitute.For<ILogger<SearchService>>(), provider.GetRequiredService<IServiceScopeFactory>(),
            Substitute.For<IConnectionService>(), unitOfWork, Substitute.For<ISettingsService>(),
            new SearchMetrics(TestMetrics.MeterFactory), TestMetrics.Release());

        await service.SearchReleases([Provider.TappyToon], CancellationToken.None);

        var saved = await context.ProviderSettings.AsNoTracking().SingleAsync();
        Assert.Equal("renewed", saved.GetKey(TappyToonSession.SessionCookie));
        Assert.Equal(0, saved.GetKey(ProviderSettings.ConsecutiveFailures));
    }

    [Theory]
    [InlineData("First pack", "First pack")]
    [InlineData(" ", "Spice and Wolf")]
    [InlineData(null, "Spice and Wolf")]
    public async Task SearchReleasesForSeries_UsesTitlesFromMetadata_OrThoseOfTheSeries(string? searchTitle, string expected)
    {
        List<string> searched = [];
        var repository = Substitute.For<IContentRepository>();
        repository.SearchReleases(Arg.Do<string>(searched.Add), 1, Arg.Any<CancellationToken>()).Returns(new ReleasePage([], false));

        await using var provider = new ServiceCollection()
            .AddKeyedSingleton(Provider.Nyaa, repository)
            .BuildServiceProvider();

        var service = new SearchService(Substitute.For<ILogger<SearchService>>(), provider.GetRequiredService<IServiceScopeFactory>(),
            Substitute.For<IConnectionService>(), Substitute.For<IUnitOfWork>(), Substitute.For<ISettingsService>(),
            new SearchMetrics(TestMetrics.MeterFactory), TestMetrics.Release());

        var metadata = new MetadataBag();
        if (searchTitle != null) metadata.SetKey(RequestConstants.SearchTitles, [searchTitle]);

        var series = new MonitoredSeriesSlimDto
        {
            Provider = Provider.Nyaa, Title = "Spice and Wolf", TitleOverride = string.Empty, SearchTitles = [], Metadata = [], Chapters = [],
        };

        await service.SearchReleasesForSeries(series, metadata);

        Assert.Equal(expected, searched.Single());
    }
}
