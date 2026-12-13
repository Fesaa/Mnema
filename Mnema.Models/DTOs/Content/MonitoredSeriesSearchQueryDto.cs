using Mnema.Models.Enums;

namespace Mnema.Models.DTOs.Content;

public class MonitoredSeriesSearchQueryDto
{
    public string Query { get; set; }
    public Provider? Provider { get; set; }
    public Format? Format { get; set; }
}
