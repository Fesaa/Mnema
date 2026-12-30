using System;
using System.Collections.Generic;
using Mnema.Models.Entities.Content;
using Mnema.Models.Publication;

namespace Mnema.API.Content.Parsing;

public enum FileSkipReason
{
    ChaptersNotAllowed,
    NotMonitored,
    Unmatched,
}

public static class FileSkipReasonExtensions
{
    public static string Describe(this FileSkipReason reason) => reason switch
    {
        FileSkipReason.ChaptersNotAllowed => "Chapter downloads are not allowed",
        FileSkipReason.NotMonitored => "Not monitored",
        FileSkipReason.Unmatched => "Does not match a known volume or chapter",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
    };
}
