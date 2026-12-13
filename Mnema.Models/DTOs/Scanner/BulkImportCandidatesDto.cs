using System;
using System.Collections.Generic;

namespace Mnema.Models.DTOs.Scanner;

public sealed record BulkImportCandidatesDto
{
    public required List<Guid> Ids { get; set; }
}
