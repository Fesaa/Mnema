using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;

namespace Mnema.API.Content.Providers;

public interface IChapterStore
{
    Task<ChapterPurchase> BuyChapter(ScheduledSeries series, string chapterId, int price, CancellationToken cancellationToken);
}
