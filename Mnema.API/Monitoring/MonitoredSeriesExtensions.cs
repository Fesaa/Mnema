using System;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Common.Helpers;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.API.Monitoring;

public static class MonitoredSeriesExtensions
{
    /// <summary>
    /// The (sanitized) name of the directory the series lives in, inside its BaseDir. The
    /// <see cref="RequestConstants.DirectoryOverwrite"/> if set, otherwise the title
    /// </summary>
    public static string DirectoryName(this MonitoredSeries monitoredSeries, string title)
        => monitoredSeries.Metadata.GetKey(RequestConstants.DirectoryOverwrite) ?? PathHelper.SanitizeSegment(title);

    public static MetadataBag MetadataForDownloadRequest(this IMonitoredSeriesMetadata monitoredSeries)
    {
        // When adding/removing/updating any keys here also update in monitored series component in the UI
        // As this calls the default download flow with a constructed metadata bag there

        var bag = monitoredSeries.Metadata.Copy();
        bag.SetKey(RequestConstants.HardcoverSeriesIdKey, monitoredSeries.HardcoverId);
        bag.SetKey(RequestConstants.MangaBakaKey, monitoredSeries.MangaBakaId);
        bag.SetKey(RequestConstants.ExternalIdKey, monitoredSeries.ExternalId);
        bag.SetKey(RequestConstants.FormatKey, monitoredSeries.Format);
        bag.SetKey(RequestConstants.ContentFormatKey, monitoredSeries.ContentFormat);
        bag.SetKey(RequestConstants.TitleOverride, monitoredSeries.TitleOverride);
        bag.SetKey(RequestConstants.MonitoredSeriesId, monitoredSeries.Id);
        bag.SetKey(RequestConstants.MangaBakaCollectionIdKey, monitoredSeries.MangaBakaCollectionId);
        bag.SetIfNotPresent(RequestConstants.IgnoreNonMatchedVolumes, true);

        return bag;
    }
}
