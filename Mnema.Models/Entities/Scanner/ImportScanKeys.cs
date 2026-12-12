using Mnema.Common;

namespace Mnema.Models.Entities.Scanner;

public static class ImportScanKeys
{
    public static readonly IMetadataKey<int> TotalSeries = MetadataKeys.Int(nameof(TotalSeries));
}
