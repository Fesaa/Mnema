using System;
using System.Collections.Generic;

namespace Mnema.Models.DTOs.Content;

public class AssignOriginDto
{
    public required List<Guid> ChapterIds { get; set; }
    public required string ReleaseName { get; set; }
}
