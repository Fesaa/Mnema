using System;
using System.Collections.Generic;
using Mnema.Common.StringFormatter;
using Mnema.Models.Entities;
using Mnema.Models.Enums;
using Mnema.Models.Publication;

namespace Mnema.API.Content.Parsing;

public interface INamingService
{
    public const string DefaultChapterFormat = "{Title}[ Vol. {Volume}][ Ch. {Chapter:#4}]";
    public const string DefaultOneShotFormat = "{Title}[ {ChapterTitle}]";
    public const string DefaultBookFormat = "{Title}[ Vol. {Volume}][ - {BookTitle}]";

    IStringFormatter<ChapterNameContext> ChapterFormatter { get; }
    IStringFormatter<ChapterNameContext> OneShotFormatter { get; }
    IStringFormatter<ChapterNameContext> BookFormatter { get; }

    [Obsolete("Do not use for new stuff, only for MP compat")]
    string GetVolumeDirectoryName(string title, string volumeMarker);

    string GetVolumeFileName(string title, string volumeMarker);

    string GetChapterFileName(Preferences preferences, string title, Chapter chapter, ContentFormat? contentFormat,
        IReadOnlyCollection<string>? existingPaths = null);
}

public record ChapterNameContext(string Title, Chapter Chapter);
