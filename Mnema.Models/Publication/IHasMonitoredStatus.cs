using Mnema.Models.Entities.Content;

namespace Mnema.Models.Publication;

public interface IHasMonitoredStatus: IHasFilePath
{
    MonitoredChapterStatus Status { get; }
}
