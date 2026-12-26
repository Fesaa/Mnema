using System.Collections.Generic;

namespace Mnema.Providers.Repositories.TappyToon;

public record TappyToonComic
{
    public int Id { get; set; }
    public string Slug { get; set; }
    public string Locale { get; set; }
    public string Category { get; set; }

    public string Title { get; set; }

    public string LongDescription { get; set; }
    public string CoverImageUrl { get; set; }

    public int TotalChaptersCount { get; set; }
    public int? UnreadChaptersCount { get; set; }
    public bool IsCompleted { get; set; }
    public bool IsSuperHighQualitySupported { get; set; }

    public List<TappyToonAuthor> Authors { get; set; }
    public List<TappyToonGenre> Genres { get; set; }
    /// <summary>
    /// Tags
    /// </summary>
    public List<string> MajorLabels { get; set; }

}

public record TappyToonChapter
{
    public int Id { get; set; }
    public int Order { get; set; }
    public string Title { get; set; }
    public bool IsUserUnlocked { get; set; }
    public bool IsFree { get; set; }
}

public record TappyToonContents
{
    public List<TappyToonMedia> Media { get; set; }
}

public record TappyToonMedia
{
    public int SortKey { get; set; }
    public string Path { get; set; }
}

public record TappyToonGenre
{
    public int Id { get; set; }
    public string Name { get; set; }
}

public record TappyToonAuthor
{
    public int Id { get; set; }
    public string Name { get; set; }
}
