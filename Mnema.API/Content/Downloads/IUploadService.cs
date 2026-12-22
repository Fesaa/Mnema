using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Mnema.API.Scheduling;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Enums;

namespace Mnema.API.Content.Downloads;

public sealed record UploadFile(string FileName, long Length, Stream Content);

public interface IUploadService
{
    Task<StagedUploadDto?> UploadForMonitoredSeries(Guid monitoredSeriesId, IList<UploadFile> files, bool start, CancellationToken cancellationToken);
    Task<StagedUploadDto?> UploadForExternalId(MetadataProvider provider, string externalId, MetadataKind kind, string baseDir, IList<UploadFile> files, bool start, CancellationToken cancellationToken);
    Task Start(Guid droppedContentId, IReadOnlyList<UpdateDownloadFileMarkersDto> files, CancellationToken cancellationToken);
    Task Cancel(Guid droppedContentId, CancellationToken cancellationToken);
    Task RemoveInterrupted(CancellationToken cancellationToken);

    [AutomaticRetry(Attempts = 0)]
    [Queue(HangfireQueue.TorrentCleanup)]
    [DisableConcurrentExecution(timeoutInSeconds: 86400 * 2)]
    Task Cleanup(Guid droppedContentId, CancellationToken cancellationToken);
}
