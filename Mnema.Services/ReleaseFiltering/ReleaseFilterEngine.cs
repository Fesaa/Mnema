using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Mnema.API;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Enums;

namespace Mnema.Services.ReleaseFiltering;

internal sealed class ReleaseFilterEngine(
    ILogger<ReleaseFilterEngine> logger,
    IUnitOfWork unitOfWork,
    ReleaseFilterPipelineCache pipelineCache) : IReleaseFilterEngine
{
    public async Task<ReleaseEvaluation> EvaluateAsync(ReleaseContext context, CancellationToken ct = default)
    {
        if (!pipelineCache.TryGet(context.Provider, out var pipeline))
        {
            var rules = await unitOfWork.ReleaseFilterRuleRepository.GetEnabledForProvider(context.Provider, ct);
            pipeline = ReleaseFilterPipeline.Build(rules);
            pipelineCache.Set(context.Provider, pipeline);
        }

        var evaluation = pipeline!.Evaluate(context);

        logger.LogTrace("Release filter evaluation for {Provider} '{Title}': rejected={Rejected}, score={Score}, reason={Reason}",
            context.Provider, context.Title, evaluation.Rejected, evaluation.Score, evaluation.Reason);

        return evaluation;
    }

    public void Invalidate()
    {
        pipelineCache.Clear();
    }

    public IReadOnlyList<ReleaseFilterFieldInfo> GetFieldInfos()
    {
        return ReleaseFilterFieldExtensions.AllFields
            .Select(f => new ReleaseFilterFieldInfo(f, f.Type(), f.OperatorsFor()))
            .ToList();
    }
}
