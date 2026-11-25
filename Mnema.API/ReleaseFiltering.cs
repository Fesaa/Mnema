using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;

namespace Mnema.API;

public interface IReleaseFilterEngine
{
    /// <summary>
    ///     Evaluates the (cached, compiled) pipeline against the given release context
    /// </summary>
    Task<ReleaseEvaluation> EvaluateAsync(ReleaseContext context, CancellationToken ct = default);

    /// <summary>
    ///     Drops the cached pipeline, forcing a rebuild from the database on next use
    /// </summary>
    void Invalidate();

    /// <summary>
    ///     The form used to create/edit a rule, generated from the field metadata
    /// </summary>
    FormDefinition GetRuleForm();

    /// <summary>
    ///     Metadata for every filterable field, used to drive dependent form controls (I.e. operators per field)
    /// </summary>
    IReadOnlyList<ReleaseFilterFieldInfo> GetFieldInfos();
}
