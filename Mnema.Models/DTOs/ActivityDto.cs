using System;
using System.Collections.Generic;
using Mnema.Models.Enums;

namespace Mnema.Models.DTOs;

public sealed record ActivityDto
{
    public required Guid Id { get; init; }
    public required ActivityCategory Category { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public ActivityStatus Status { get; init; } = ActivityStatus.Running;

    public required IReadOnlyList<float> StageWeights { get; init; }
    public int Stage { get; init; } = 1;
    public float? StageProgress { get; init; }

    public required DateTime StartedUtc { get; init; }
    public DateTime? FinishedUtc { get; init; }

    public int Revision { get; init; }
}
