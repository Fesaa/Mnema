using System.Collections.Generic;
using System.Linq;
using Mnema.Common.Extensions;
using Mnema.Models.External;
using Mnema.Models.GenericForms;
using Mnema.Models.Publication;

namespace Mnema.Models.DTOs.Content;

[Form("series.edit-file-metadata")]
public sealed class FileMetadataDto
{
    [FormField(Row = "title")]
    public string Title { get; set; }
    [FormField(Row = "title")]
    public string Volume { get; set; }
    [FormField(Row = "title")]
    public string Chapter { get; set; }
    [SelectField("pipes.age-rating-pipe", Row = "details")]
    public AgeRating AgeRating { get; set; }
    [FormField(Row = "details")]
    public string Isbn { get; set; }
    [FormField(Row = "details")]
    public int Count { get; set; }
    [TextAreaField(ForceSingle = true)]
    public string Summary { get; set; }
    [FormField]
    public List<string> Tags { get; set; }
    [FormField]
    public List<string> Genres { get; set; }
    [FormField]
    public List<string> Writers { get; set; }
    [FormField]
    public List<string> Colorists { get; set; }
    [FormField]
    public List<string> Letterers { get; set; }
    [FormField]
    public List<string> Translators { get; set; }
    [FormField]
    public List<string> Publishers { get; set; }
    [ArrayField(Inline = true)]
    public List<WebLink> WebLinks { get; set; }

    public static FileMetadataDto? FromComicInfo(ComicInfo? comicInfo)
    {
        if (comicInfo == null) return null;

        return new FileMetadataDto
        {
            Title = comicInfo.Title,
            Summary = comicInfo.Summary,
            Volume = comicInfo.Volume,
            Chapter = comicInfo.Number,
            AgeRating = comicInfo.AgeRating,
            Genres = comicInfo.Genre.SplitNonEmpty(","),
            Tags = comicInfo.Tags.SplitNonEmpty(","),
            WebLinks = comicInfo.Web.SplitNonEmpty(",").Select(url => new WebLink(url)).ToList(),
            Writers = comicInfo.Writer.SplitNonEmpty(","),
            Colorists = comicInfo.Colorist.SplitNonEmpty(","),
            Letterers = comicInfo.Letterer.SplitNonEmpty(","),
            Translators = comicInfo.Translator.SplitNonEmpty(","),
            Publishers = comicInfo.Publisher.SplitNonEmpty(","),
            Isbn = comicInfo.Isbn,
            Count = comicInfo.Count
        };
    }
}

public sealed record WebLink([property: FormField(HideText = true)] string Url);
