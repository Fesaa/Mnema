using System;

namespace Mnema.Models.Entities.Content;

public class DownloadFile
{
    public required string FileName { get; set; }
    public required string FullPath { get; set; }
    public required long FileSize { get; set; }
    public required string? VolumeMarker { get; set; }
    public required string? ChapterMarker { get; set; }
    public required bool Selected { get; set; } = true;
    public Guid? MonitoredChapterId { get; set; }
    /// <summary>
    /// True if this file has been processed in cleanup
    /// </summary>
    public bool Processed { get; set; } = false;
    /// <summary>
    /// User path the file was imported to. Null for processed files that did not match anything
    /// </summary>
    public string? ImportedPath { get; set; }
    /// <summary>
    /// User path of the file in the library this one replaces
    /// </summary>
    public string? ReplacesPath { get; set; }
    /// <summary>
    /// The profile is not checked for files picked by hand
    /// </summary>
    public bool PickedByHand { get; set; }
}
