using System;
using Mnema.Models.Enums;

namespace Mnema.Models.DTOs.Scanner;

public sealed record ImportOutcome(Guid Id, Guid? MonitoredSeriesId, ImportFailureReason? FailureReason)
{
    public bool Succeeded => FailureReason is null;

    public static ImportOutcome Success(Guid id, Guid monitoredSeriesId) => new(id, monitoredSeriesId, null);

    public static ImportOutcome Failure(Guid id, ImportFailureReason reason) => new(id, null, reason);
}
