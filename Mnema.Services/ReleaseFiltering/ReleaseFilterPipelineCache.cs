using System.Collections.Concurrent;
using Mnema.Models.Enums;

namespace Mnema.Services.ReleaseFiltering;

public sealed class ReleaseFilterPipelineCache
{
    private readonly ConcurrentDictionary<Provider, ReleaseFilterPipeline> _pipelines = new();

    public bool TryGet(Provider provider, out ReleaseFilterPipeline? pipeline)
    {
        return _pipelines.TryGetValue(provider, out pipeline);
    }

    public void Set(Provider provider, ReleaseFilterPipeline pipeline)
    {
        _pipelines[provider] = pipeline;
    }

    public void Clear()
    {
        _pipelines.Clear();
    }
}
