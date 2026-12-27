using System;
using System.Collections.Generic;

namespace Mnema.Models.DTOs.External;

public record ReleaseInfoDto
{
    public string Title {  get; init; }
    public string Description { get; init; }
    public string Url { get; init; }

    public Version Version {  get; init; }
    public bool IsInstalled {  get; init; }
    public bool IsPrerelease {  get; init; }
    public DateTime ReleaseDate {  get; init; }

    public List<string> Added { get; init; }
    public List<string> Removed { get; init; }
    public List<string> Changed { get; init; }
    public List<string> Fixed { get; init; }

}
