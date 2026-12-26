using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Content.Providers;
using Mnema.API.Data;
using Mnema.API.Metrics;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Enums;
using Mnema.Services;
using Mnema.Tests.Common;
using NSubstitute;

namespace Mnema.Tests.Services;

[TestSubject(typeof(SearchService))]
public class SearchServiceTests
{
    [Theory]
    [InlineData("First pack", "First pack")]
    [InlineData(" ", "Spice and Wolf")]
    [InlineData(null, "Spice and Wolf")]
    public async Task SearchReleasesForSeries_UsesTitlesFromMetadata_OrThoseOfTheSeries(string? searchTitle, string expected)
    {
        List<string> searched = [];
        var repository = Substitute.For<IContentRepository>();
        repository.SearchReleases(Arg.Do<string>(searched.Add), Arg.Any<CancellationToken>()).Returns(new List<FeedRelease>());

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
