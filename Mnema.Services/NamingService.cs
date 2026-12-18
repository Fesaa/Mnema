using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Parsing;
using Mnema.Common.Extensions;
using Mnema.Common.Helpers;
using Mnema.Common.StringFormatter;
using Mnema.Models.Entities;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;

namespace Mnema.Services;

public class NamingService(ILogger<NamingService> logger, IParserService parserService) : INamingService
{
    public IStringFormatter<ChapterNameContext> ChapterFormatter { get; } = new StringFormatter<ChapterNameContext>()
        .WithVariable("Title", c => c.Title)
        .WithVariable("Volume", c => parserService.IsLooseLeafVolume(c.Chapter.VolumeMarker) ? null : c.Chapter.VolumeMarker)
        .WithVariable("ChapterTitle", c => c.Chapter.Title)
        // Left out when it repeats the title: a standalone book, or a first book named after its series
        .WithVariable("BookTitle", c => string.Equals(c.Chapter.Title.Trim(), c.Title.Trim(), StringComparison.OrdinalIgnoreCase)
            ? null
            : c.Chapter.Title)
        .WithVariable("Chapter", new VariableDefinitionBuilder<ChapterNameContext>()
            .WithResolver(new ChapterMarkerStringResolver(logger, parserService))
            .WithSpecValidator(new NumberSpecValidator())
            .Build())
        .WithVariable("Date", new VariableDefinitionBuilder<ChapterNameContext>()
            .WithResolver((c, spec) => c.Chapter.ReleaseDate?.ToString(spec ?? "yyyy-MM-dd"))
            .WithSpecValidator(new DateSpecValidator())
            .Build());

    public IStringFormatter<ChapterNameContext> OneShotFormatter => ChapterFormatter;
    public IStringFormatter<ChapterNameContext> BookFormatter => ChapterFormatter;

    public string GetVolumeDirectoryName(string title, string volumeMarker)
        => GetVolumeFileName(title, volumeMarker);

    public string GetVolumeFileName(string title, string volumeMarker)
        => $"{title} Vol. {volumeMarker}";

    public string GetChapterFileName(Preferences preferences, string title, Chapter chapter, ContentFormat? contentFormat,
        IReadOnlyCollection<string>? existingPaths = null)
    {
        var ctx = new ChapterNameContext(title, chapter);

        var (format, defaultFormat) = contentFormat switch
        {
            ContentFormat.Book => (preferences.BookFileFormat, INamingService.DefaultBookFormat),
            _ when chapter.IsOneShot => (preferences.OneShotFileFormat, INamingService.DefaultOneShotFormat),
            _ => (preferences.ChapterFileFormat, INamingService.DefaultChapterFormat),
        };

        var errors = ChapterFormatter.Validate(format);
        if (string.IsNullOrEmpty(format) || errors.Count > 0)
        {
            logger.LogWarning("Empty or invalid format, falling back to default format. {Format}: {Errors}",
                format, string.Join(", ", errors));

            format = defaultFormat;
        }

        var fileName = ChapterFormatter.Apply(format, ctx);

        return chapter.IsOneShot ? EnsureUnique(fileName, chapter.Title, existingPaths ?? []) : fileName;
    }

    private string EnsureUnique(string fileName, string title, IReadOnlyCollection<string> existingPaths)
    {
        var idx = 0;
        var finalFileName = fileName;

        while (existingPaths.Contains(finalFileName))
        {
            finalFileName = $"{fileName} ({idx})";

            if (idx >= 25)
            {
                logger.LogWarning("More than 25 one shots with the same name for {Title}, generating random number", title);
                finalFileName = $"{fileName} ({Random.Shared.Next()})";
                break;
            }

            idx++;
        }

        return finalFileName;
    }
}

internal class ChapterMarkerStringResolver(ILogger<NamingService> logger, IParserService parserService) : IStringResolver<ChapterNameContext>
{
    public string? Resolve(ChapterNameContext ctx, string? spec)
    {
        if (parserService.IsDefaultChapter(ctx.Chapter.ChapterMarker))
            return null;

        if (string.IsNullOrEmpty(ctx.Chapter.ChapterMarker))
            return null;

        var number = ctx.Chapter.ChapterNumber();
        if (number is null)
        {
            logger.LogWarning("Failed to parse chapter number for marker {ChapterMarker}, not padding", ctx.Chapter.ChapterMarker);
            return ctx.Chapter.ChapterMarker;
        }

        if (string.IsNullOrEmpty(spec))
            return ctx.Chapter.ChapterMarker;

        var width = int.Parse(spec[1..]);
        return ctx.Chapter.ChapterMarker.PadFloat(width, '0');
    }
}
