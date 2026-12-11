using System;
using System.Collections.Generic;

namespace Mnema.Models.DTOs.Scanner;

public sealed record BulkImportScanResultsDto
{
    public required List<Guid> Ids { get; set; }
}
