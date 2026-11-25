using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Mnema.API;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Enums;

namespace Mnema.Services.ReleaseFiltering;

internal sealed class ReleaseFilterEngine(
    ILogger<ReleaseFilterEngine> logger,
    IUnitOfWork unitOfWork,
    ReleaseFilterPipelineCache pipelineCache) : IReleaseFilterEngine
{
    public async Task<ReleaseEvaluation> EvaluateAsync(ReleaseContext context, CancellationToken ct = default)
    {
        var rules = await unitOfWork.ReleaseFilterRuleRepository.GetEnabledForProvider(context.Provider, ct);
        var pipeline = pipelineCache.GetOrBuild(rules);

        var evaluation = pipeline.Evaluate(context);

        logger.LogDebug("Release filter evaluation for {Provider} '{Title}': rejected={Rejected}, score={Score}, reason={Reason}",
            context.Provider, context.Title, evaluation.Rejected, evaluation.Score, evaluation.Reason);

        return evaluation;
    }

    public void Invalidate()
    {
        pipelineCache.Clear();
    }

    public FormDefinition GetRuleForm()
    {
        return new FormDefinition
        {
            Key = "release-filter-rule",
            Controls =
            [
                new TextFieldDefinition
                {
                    Field = nameof(ReleaseFilterRuleDto.Name).ToCamelCase(),
                    ForceSingle = true,
                },
                new FormFieldRow
                {
                    Controls =
                    [
                        FormFieldDefinitions.EnumDropDown<ReleaseFilterField>(nameof(ReleaseFilterRuleDto.Field).ToCamelCase(), "release-filter-field-pipe"),
                        FormFieldDefinitions.EnumDropDown<ReleaseFilterOperator>(nameof(ReleaseFilterRuleDto.Operator).ToCamelCase(), "release-filter-operator-pipe"),
                    ]
                },
                new TextFieldDefinition
                {
                    Field = nameof(ReleaseFilterRuleDto.Value).ToCamelCase(),
                    ForceSingle = true,
                },
                new FormFieldRow
                {
                    Controls =
                    [
                        FormFieldDefinitions.EnumDropDown<ReleaseFilterAction>(nameof(ReleaseFilterRuleDto.Action).ToCamelCase(), "release-filter-action-pipe"),
                        new IntegerFieldDefinition
                        {
                            Field = nameof(ReleaseFilterRuleDto.Score).ToCamelCase(),
                        },
                    ]
                },
                new FormFieldRow
                {
                    Controls =
                    [
                        new SwitchFieldDefinition
                        {
                            Field = nameof(ReleaseFilterRuleDto.Enabled).ToCamelCase(),
                        },
                        new IntegerFieldDefinition
                        {
                            Field = nameof(ReleaseFilterRuleDto.Order).ToCamelCase(),
                        },
                    ]
                },
            ]
        };
    }

    public IReadOnlyList<ReleaseFilterFieldInfo> GetFieldInfos()
    {
        return ReleaseFilterFieldExtensions.AllFields
            .Select(f => new ReleaseFilterFieldInfo(f, f.Type(), f.OperatorsFor()))
            .ToList();
    }
}
