using System;
using System.Threading.Tasks;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Enums;

namespace Mnema.API.Notifications;

public interface IMessageService
{
    Task SizeUpdate(string contentId, string newSize);
    Task ProgressUpdate(string contentId, ContentSpeedUpdate progressSpeedUpdate);
    Task StateUpdate(string contentId, ContentState state);

    Task AddContent(DownloadInfo info);
    Task UpdateContent(DownloadInfo info);
    Task BulkContentInfoUpdate(DownloadInfo[] downloadInfos);
    Task DeleteContent(string contentId);
    Task RefreshDashboard();

    Task NotificationAdded(int amount);
    Task NotificationRemoved(int amount);
    Task Notify(NotificationDto notification);

    Task MetadataRefreshed(Guid seriesId);
    Task ScanUpdated(Guid scanId, ImportRunStatus status, int? processed = null, int? total = null);
    Task ActivityUpdated(ActivityDto activity);
}
