using System.Linq;
using Microsoft.Extensions.Localization;
using Mnema.Models.DTOs.Content;

namespace Mnema.Services.Localization;

internal static class NotificationTexts
{
    public static string ToMessage(this DownloadProblems problems, IStringLocalizer localizer)
    {
        var chapters = problems.Chapters.Select(c => $"- {c.Name}: {c.Error}");
        return $"{localizer["notifications.problems", problems.Downloaded, problems.Total]}\n{string.Join('\n', chapters)}";
    }

    public static string ToMessage(this ChapterPurchaseInfo info, IStringLocalizer localizer, int maxChapters = int.MaxValue)
    {
        return info.ToMessage(maxChapters, localizer["notifications.points"], localizer["notifications.more-chapters"]);
    }
}
