using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Mnema.Models.Entities.Content;

namespace Mnema.Services.ReleaseFiltering;

public sealed class ReleaseFilterPipelineCache
{
    private readonly Lock _lock = new();
    private readonly Dictionary<long, ReleaseFilterPipeline> _pipelines = new();

    public ReleaseFilterPipeline GetOrBuild(List<ReleaseFilterRule> rules)
    {
        var version = ComputeVersion(rules);

        lock (_lock)
        {
            if (_pipelines.TryGetValue(version, out var cached))
                return cached;

            var pipeline = ReleaseFilterPipeline.Build(rules);

            // Bound the cache, rules change rarely so a handful of versions is plenty
            if (_pipelines.Count >= 8)
                _pipelines.Clear();

            _pipelines[version] = pipeline;
            return pipeline;
        }
    }

    public void Clear()
    {
        lock (_lock)
            _pipelines.Clear();
    }

    private static long ComputeVersion(List<ReleaseFilterRule> rules)
    {
        return rules.Aggregate(17L, (hash, rule) => hash * 31 + rule.Id.GetHashCode() * 17L + rule.LastModifiedUtc.Ticks);
    }
}
