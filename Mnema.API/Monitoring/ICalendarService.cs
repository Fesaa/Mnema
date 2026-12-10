using System.Threading;
using System.Threading.Tasks;

namespace Mnema.API.Monitoring;

public interface ICalendarService
{
    Task<string> CreateCalendar(CancellationToken cancellationToken);
}
