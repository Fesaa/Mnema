using Mnema.Models.Enums;
using Mnema.Models.Publication;

namespace Mnema.Models.DTOs.Content;

public class MonitoredSeriesSearchQueryDto
{
    public string Query { get; set; }
    public Provider? Provider { get; set; }
    public Format? Format { get; set; }
    /// <summary>
    /// Slightly misleading. Filters on Ongoing => Ongoing, Anything else => Others except Unknown
    /// </summary>
    public PublicationStatus? PublicationStatus { get; set; }
}
