using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.External;
using Mnema.Models.Entities;
using Mnema.Models.Enums;
using Mnema.Models.Publication;

namespace Mnema.API.Metadata;

public interface IMetadataResolver
{
    Task<Series?> ResolveSeriesAsync(Provider providers, MetadataBag metadata, CancellationToken cancellationToken = default);
    ChapterResolutionResult ResolveChapter(string fileName, Series? series, ContentFormat contentFormat);
}

public static class MetadataResolverOptions
{
    public static readonly IMetadataKey<bool> EnrichWithCovers = MetadataKeys.Bool("enrich-with-covers");
}

public record ChapterResolutionResult(string? Volume, string? Chapter, Chapter? ChapterEntity);
