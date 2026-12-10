using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Notifications;
using Mnema.Models.DTOs;
using Mnema.Models.Entities;

namespace Mnema.Database.Repositories;

public class NotificationRepository(MnemaDataContext ctx, IMapper mapper) : AbstractEntityRepository<Notification, NotificationDto>(ctx, mapper), INotificationRepository
{
    public Task<int> MarkNotificationsAsRead(IEnumerable<Guid> ids)
    {
        return Ctx.Notifications
            .Where(n => ids.Contains(n.Id))
            .ExecuteUpdateAsync(n
                => n.SetProperty(p => p.Read, true));
    }

    public Task<int> MarkNotificationsAsUnRead(IEnumerable<Guid> ids)
    {
        return Ctx.Notifications
            .Where(n => ids.Contains(n.Id))
            .ExecuteUpdateAsync(n
                => n.SetProperty(p => p.Read, false));
    }

    public Task DeleteNotifications(IEnumerable<Guid> ids)
    {
        return Ctx.Notifications
            .Where(n => ids.Contains(n.Id))
            .ExecuteDeleteAsync();
    }

    public Task<int> UnReadNotifications()
    {
        return Ctx.Notifications
            .Where(n => !n.Read)
            .CountAsync();
    }

    public void AddNotification(Notification notification)
    {
        Ctx.Notifications.Add(notification).State = EntityState.Added;
    }
}
