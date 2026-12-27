using System;

namespace Mnema.Models.DTOs.External;

public record GitHubReleaseDto
{
    public string HtmlUrl { get; set; }
    public string TagName { get; set; }
    public string? Name { get; set; }
    public bool Prerelease { get; set; }
    public string? Body { get; set; }
    public DateTime PublishedAt { get; set; }
}
