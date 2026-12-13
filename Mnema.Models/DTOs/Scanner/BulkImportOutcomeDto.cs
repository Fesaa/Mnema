using System.Collections.Generic;
using System.Linq;

namespace Mnema.Models.DTOs.Scanner;

public sealed record BulkImportOutcomeDto(int Succeeded, int Failed, IReadOnlyList<ImportOutcome> Failures)
{
    public static BulkImportOutcomeDto From(IReadOnlyCollection<ImportOutcome> outcomes)
    {
        var failures = outcomes.Where(o => !o.Succeeded).ToList();

        return new BulkImportOutcomeDto(outcomes.Count - failures.Count, failures.Count, failures);
    }
}
