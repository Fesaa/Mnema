using System;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;

namespace Mnema.API.Notifications;

public enum MessageEventType
{
    ContentInfoUpdate,
    ContentSizeUpdate,
    ContentProgressUpdate,
    AddContent,
    DeleteContent,
    ContentStateUpdate,
    Notification,
    NotificationRead,
    NotificationAdd,
    BulkContentInfoUpdate,
    MetadataRefreshed,
    RefreshDashboard,
    ScanUpdated,
    ActivityUpdated,
}
