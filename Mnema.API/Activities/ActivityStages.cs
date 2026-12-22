using System;
using System.Collections.Generic;
using System.Linq;

namespace Mnema.API.Activities;

public sealed class ActivityStages
{
    public static readonly ActivityStages Single = Equal(1);

    public IReadOnlyList<float> Weights { get; }

    private ActivityStages(IReadOnlyList<float> weights) => Weights = weights;

    public static ActivityStages Equal(int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);

        return new ActivityStages(Enumerable.Repeat(1f / count, count).ToArray());
    }

    public static ActivityStages Weighted(params float[] weights)
    {
        if (weights.Length == 0)
            throw new ArgumentException("At least one stage is required", nameof(weights));

        if (weights.Any(w => !float.IsFinite(w) || w <= 0))
            throw new ArgumentException("Every stage must have a weight larger than 0", nameof(weights));

        var total = weights.Sum();
        return new ActivityStages([.. weights.Select(w => w / total)]);
    }

    public static implicit operator ActivityStages(int count) => Equal(count);
}
