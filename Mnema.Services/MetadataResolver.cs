using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Providers;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.Common;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities;
using Mnema.Models.Enums;
using Mnema.Models.Publication;

namespace Mnema.Services;

public class MetadataResolver(
    IParserService parserService,
    [FromKeyedServices(key: MetadataProvider.Hardcover)] IMetadataProviderService hardcoverMetadataProvider,
    [FromKeyedServices(key: MetadataProvider.Mangabaka)] IMetadataProviderService mangabakaMetadataProvider,
    IServiceProvider serviceProvider,
    IUnitOfWork unitOfWork
    ): IMetadataResolver
{
    public async Task<Series?> ResolveSeriesAsync(Provider provider, MetadataBag metadata,
        CancellationToken cancellationToken = default)
    {
        var hardCoverId = metadata.GetKey(RequestConstants.HardcoverSeriesIdKey);
        var hardcoverBookId = metadata.GetKey(RequestConstants.HardcoverBookIdKey);
        var mangaBakaId = metadata.GetKey(RequestConstants.MangaBakaKey);
        var externalId = metadata.GetKey(RequestConstants.ExternalIdKey);

        Dictionary<MetadataProvider, Series?> series = [];

        // Book id takes priority
        if (!string.IsNullOrEmpty(hardcoverBookId))
        {
            series[MetadataProvider.Hardcover] = hardcoverMetadataProvider is IBookMetadataProviderService bookProvider
                ? await bookProvider.GetBook(hardcoverBookId, metadata, cancellationToken)
                : null;
        }
        else if (!string.IsNullOrEmpty(hardCoverId))
        {
            series[MetadataProvider.Hardcover] = await hardcoverMetadataProvider.GetSeries(hardCoverId, metadata, cancellationToken);
        }

        if (!string.IsNullOrEmpty(mangaBakaId))
        {
            series[MetadataProvider.Mangabaka] = await mangabakaMetadataProvider.GetSeries(mangaBakaId, metadata, cancellationToken);
        }

        if (!string.IsNullOrEmpty(externalId))
        {
            var repo = serviceProvider.GetKeyedService<IRepository>(provider);
            if (repo != null)
            {
                series[MetadataProvider.Upstream] = await repo.SeriesInfo(new DownloadRequestDto
                {
                    Provider = provider,
                    Id = externalId,
                    BaseDir = string.Empty,
                    TempTitle = string.Empty,
                    Metadata = metadata
                }, cancellationToken);
            }
        }

        var settings = await unitOfWork.MetadataProviderSettingsRepository.GetAll(cancellationToken);

        var mergedSeries = MergeSeries(series, settings);
        if (mergedSeries == null || !metadata.GetKey(MetadataResolverOptions.EnrichWithCovers))
            return mergedSeries;

        var metadataIds = new Dictionary<MetadataProvider, string?>
        {
            [MetadataProvider.Mangabaka] = mangaBakaId,
            [MetadataProvider.Hardcover] = string.IsNullOrEmpty(hardcoverBookId) ? hardCoverId : null,
        };

        var coverProviders = settings
            .Where(s => s.Enabled)
            .OrderBy(s => s.Priority)
            .Select(s => s.MetadataProvider);

        foreach (var metadataProvider in coverProviders)
        {
            if (!metadataIds.TryGetValue(metadataProvider, out var metadataExternalId) ||
                string.IsNullOrEmpty(metadataExternalId))
            {
                continue;
            }

            List<Cover> covers;
            switch (metadataProvider)
            {
                case MetadataProvider.Mangabaka:
                    covers = await mangabakaMetadataProvider.GetCovers(metadataExternalId, cancellationToken);
                    break;
                case MetadataProvider.Hardcover:
                    covers = await hardcoverMetadataProvider.GetCovers(metadataExternalId, cancellationToken);
                    break;
                default:
                    continue;
            }

            InsertCovers(mergedSeries, covers);
        }

        return mergedSeries;
    }

    private Series? MergeSeries(Dictionary<MetadataProvider, Series?> series, List<MetadataProviderSettings> settings)
    {
        if (series.All(kv => kv.Value == null))
            return null;

        var mergedSeries = new Series
        {
            Id = string.Empty,
            Title = string.Empty,
            Summary = string.Empty,
            Status = PublicationStatus.Unknown,
            Tags = [],
            People = [],
            Links = [],
            Chapters = []
        };

        var sorted = settings
            .Where(s => s.Enabled)
            .OrderBy(s => s.Priority);

        foreach (var setting in sorted)
        {
            if (!series.TryGetValue(setting.MetadataProvider, out var seriesEntity) || seriesEntity == null)
            {
                continue;
            }

            Merge(setting, mergedSeries, seriesEntity, setting.MetadataProvider == MetadataProvider.Upstream);
        }

        // Mangabaka is the most reliable source for the content format (Hardcover often reports manga as books),
        if (series.TryGetValue(MetadataProvider.Mangabaka, out var mangabakaSeries) && mangabakaSeries?.ContentFormat != null)
        {
            mergedSeries.ContentFormat = mangabakaSeries.ContentFormat;
        }

        if (series.TryGetValue(MetadataProvider.Upstream, out var upstreamSeries) && upstreamSeries != null)
        {
            var upstreamSettings = settings.FirstOrDefault(s => s.MetadataProvider == MetadataProvider.Upstream);
            if (upstreamSettings?.Enabled != true)
            {
                upstreamSettings ??= new MetadataProviderSettings
                {
                    MetadataProvider = MetadataProvider.Upstream,
                    Chapters = true,
                    ChapterTitle = true,
                    ChapterSummary = true,
                    ChapterCoverUrl = true,
                    ChapterReleaseDate = true,
                    ChapterPeople = true,
                    ChapterTags = true,
                };

                Merge(upstreamSettings, mergedSeries, upstreamSeries, isUpstream: true, mergeSeriesFields: false);
            }
        }

        return mergedSeries;
    }

    private void MergeSeriesFields(MetadataProviderSettings settings, Series into, Series from)
    {
        if (string.IsNullOrEmpty(into.Id) && !string.IsNullOrEmpty(from.Id))
        {
            into.Id = from.Id;
        }

        if (settings.SeriesTitle && string.IsNullOrEmpty(into.Title))
        {
            into.Title = from.Title;
        }

        if (settings.SeriesSummary && string.IsNullOrEmpty(into.Summary))
        {
            into.Summary = from.Summary;
        }

        if (settings.SeriesLocalizedName && string.IsNullOrEmpty(into.LocalizedSeries))
        {
            into.LocalizedSeries = from.LocalizedSeries;
        }

        if (settings.SeriesCoverUrl && string.IsNullOrEmpty(into.CoverUrl) && !string.IsNullOrEmpty(from.CoverUrl))
        {
            into.CoverUrl = from.CoverUrl;
        }

        if (string.IsNullOrEmpty(into.OriginalLanguage) && !string.IsNullOrEmpty(from.OriginalLanguage))
        {
            into.OriginalLanguage = from.OriginalLanguage;
        }

        if (string.IsNullOrEmpty(into.RefUrl))
        {
            into.RefUrl = from.RefUrl;
        }
        else if (!string.IsNullOrEmpty(from.RefUrl) && !into.Links.Contains(from.RefUrl))
        {
            into.Links.Add(from.RefUrl);
        }

        if (settings.SeriesPublicationStatus)
        {
            if (into.Status == PublicationStatus.Unknown)
            {
                into.Status = from.Status;
            }

            into.HighestVolumeNumber ??= from.HighestVolumeNumber;
            into.HighestChapterNumber ??= from.HighestChapterNumber;
            into.TranslationStatus ??= from.TranslationStatus;
        }

        if (settings.SeriesYear && into.Year == null)
        {
            into.Year = from.Year;
        }

        if (settings.SeriesAgeRating && (into.AgeRating == null || into.AgeRating == AgeRating.Unknown))
        {
            into.AgeRating = from.AgeRating;
        }

        if (settings.SeriesTags)
        {
            into.Tags = into.Tags
                .Concat(from.Tags)
                .DistinctBy(t => t.Value.ToNormalized())
                .ToList();
        }

        if (settings.SeriesPeople)
        {
            into.People = into.People.Concat(from.People)
                .DistinctBy(p => p.Name.ToNormalized())
                .ToList();
        }

        if (settings.SeriesLinks)
        {
            into.Links = into.Links.Concat(from.Links)
                .Distinct()
                .ToList();
        }

        into.ContentFormat ??= from.ContentFormat;
    }

    private void Merge(MetadataProviderSettings settings, Series into, Series from, bool isUpstream,
        bool mergeSeriesFields = true)
    {
        if (mergeSeriesFields)
        {
            MergeSeriesFields(settings, into, from);
        }

        MergeChapters(settings, into, from, isUpstream);

        if (!string.IsNullOrEmpty(from.BackgroundUrl) && (isUpstream || string.IsNullOrEmpty(into.BackgroundUrl)))
        {
            into.BackgroundUrl = from.BackgroundUrl;
            into.BackgroundOverlayUrl = from.BackgroundOverlayUrl;
        }

        if (!isUpstream)
            return;

        if (!string.IsNullOrEmpty(from.Id))
            into.Id = from.Id;

        if (!string.IsNullOrEmpty(from.OriginalLanguage))
            into.OriginalLanguage = from.OriginalLanguage;

        if (string.IsNullOrWhiteSpace(into.Title) && !string.IsNullOrWhiteSpace(from.Title))
            into.Title = from.Title;
    }

    private void MergeChapters(MetadataProviderSettings settings, Series into, Series from, bool isUpstream)
    {
        if (!isUpstream && !settings.Chapters)
            return;

        foreach (var fromChapter in from.Chapters)
        {
            var match = parserService.FindMatch(into.Chapters, fromChapter, allowPartialVolumeMatch: false);

            if (match != null)
            {
                MergeChapter(match, fromChapter, settings, isUpstream);
                continue;
            }

            match = new Chapter
            {
                Id = string.Empty,
                Title = string.Empty,
                VolumeMarker = string.Empty,
                ChapterMarker = string.Empty,
                Tags = [],
                People = [],
                TranslationGroups = []
            };

            MergeChapter(match, fromChapter, settings, isUpstream);
            into.Chapters.Add(match);
        }
    }

    private static void MergeChapter(Chapter into, Chapter from, MetadataProviderSettings settings, bool isUpstream)
    {

        if (string.IsNullOrEmpty(into.Id))
        {
            into.Id = from.Id;
        }

        if (settings.ChapterTitle && string.IsNullOrEmpty(into.Title))
        {
            into.Title = from.Title;
        }

        if (settings.ChapterSummary && string.IsNullOrEmpty(into.Summary))
        {
            into.Summary = from.Summary;
        }

        if (settings.ChapterCoverUrl && string.IsNullOrEmpty(into.CoverUrl))
        {
            into.CoverUrl = from.CoverUrl;
        }

        if (settings.ChapterCoverUrl && string.IsNullOrEmpty(into.ThumbnailUrl))
        {
            into.ThumbnailUrl = from.ThumbnailUrl;
        }

        if (settings.ChapterReleaseDate && into.ReleaseDate == null)
        {
            into.ReleaseDate = from.ReleaseDate;
        }

        if (settings.ChapterPeople)
        {
            into.People = into.People.Concat(from.People)
                .DistinctBy(p => p.Name)
                .ToList();

            into.TranslationGroups = into.TranslationGroups
                .Concat(from.TranslationGroups)
                .Distinct()
                .ToList();
        }

        if (settings.ChapterTags)
        {
            into.Tags = into.Tags.Concat(from.Tags)
                .DistinctBy(t => t.Value.ToNormalized())
                .ToList();
        }

        if (string.IsNullOrEmpty(into.VolumeMarker))
        {
            into.VolumeMarker = from.VolumeMarker;
        }

        if (string.IsNullOrEmpty(into.ChapterMarker))
        {
            into.ChapterMarker = from.ChapterMarker;
        }

        into.SortOrder ??= from.SortOrder;

        if (string.IsNullOrEmpty(into.RefUrl))
        {
            into.RefUrl = from.RefUrl;
        }

        if (string.IsNullOrEmpty(into.Isbn) && !string.IsNullOrEmpty(from.Isbn))
        {
            into.Isbn = from.Isbn;
        }

        if (isUpstream)
        {
            into.IsLocked = from.IsLocked;
            into.Price = from.Price;

            if (!string.IsNullOrEmpty(from.Id))
            {
                into.Id = from.Id;
                into.MetadataProvider = MetadataProvider.Upstream;
            }

            if (!string.IsNullOrEmpty(from.RefUrl))
                into.RefUrl = from.RefUrl;

            into.VolumeMarker = from.VolumeMarker;
            into.ChapterMarker = from.ChapterMarker;

            if (from.SortOrder != null)
                into.SortOrder = from.SortOrder;

            return;
        }

        into.MetadataProvider ??= settings.MetadataProvider;
    }

    private static void InsertCovers(Series series, List<Cover> covers)
    {
        foreach (var cover in covers)
        {
            var chapters = series.Chapters.Where(c =>
            {
                if (string.IsNullOrEmpty(cover.Chapter) && MatchingIfNotNull(c.VolumeMarker, cover.Volume))
                    return true;

                return MatchingIfNotNull(c.VolumeMarker, cover.Volume) && MatchingIfNotNull(cover.Chapter, c.ChapterMarker);
            });

            foreach (var chapter in chapters)
            {
                if (!string.IsNullOrEmpty(chapter.CoverUrl))
                {
                    continue;
                }

                chapter.CoverUrl = cover.Url;
                chapter.CoverFileFormat = "." + cover.Extension;
            }

        }
    }

    public ChapterResolutionResult ResolveChapter(string fileName, Series? series, ContentFormat contentFormat)
    {
        var volume = parserService.ParseVolume(fileName, contentFormat);
        var chapter = parserService.ParseChapter(fileName, contentFormat);

        volume = parserService.IsLooseLeafVolume(volume) ? null : volume;
        chapter = parserService.IsDefaultChapter(chapter) ? string.Empty : chapter;

        var chapterEntity = FindChapter(series, volume, chapter);

        return new ChapterResolutionResult(volume, chapter, chapterEntity);
    }

    private static Chapter? FindChapter(Series? series, string? volume, string? chapter)
    {
        if (series == null || (string.IsNullOrEmpty(chapter) && string.IsNullOrEmpty(volume)))
            return null;

        var match = series.Chapters.FirstOrDefault(c =>
        {
            if (string.IsNullOrEmpty(chapter) && MatchingIfNotNull(c.VolumeMarker, volume))
                return true;

            return MatchingIfNotNull(c.VolumeMarker, volume) && MatchingIfNotNull(chapter, c.ChapterMarker);
        });

        if (match != null)
            return match;

        var matchingVolumes = series.Chapters
            .Where(c => MatchingIfNotNull(c.VolumeMarker, volume))
            .ToList();

        return matchingVolumes.Count == 1 ? matchingVolumes[0] : null;
    }

    private static bool MatchingIfNotNull(string? first, string? second)
        => !string.IsNullOrEmpty(first) && !string.IsNullOrEmpty(second) && first == second;
}
