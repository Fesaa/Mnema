using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Mnema.API;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Internal;

namespace Mnema.Server.Controllers;

[Authorize(Roles.ManageSettings)]
public class ReleaseFilterController(IUnitOfWork unitOfWork, IReleaseFilterEngine filterEngine) : BaseApiController
{
    [HttpGet]
    public async Task<ActionResult<PagedList<ReleaseFilterRuleDto>>> GetRules([FromQuery] PaginationParams paginationParams)
    {
        return Ok(await unitOfWork.ReleaseFilterRuleRepository.GetAllDtosPagedOrdered(paginationParams, HttpContext.RequestAborted));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ReleaseFilterRuleDto>> GetRule(Guid id)
    {
        var rule = await unitOfWork.ReleaseFilterRuleRepository.GetDtoById(id, HttpContext.RequestAborted);
        if (rule == null) return NotFound();

        return Ok(rule);
    }

    [HttpPost]
    public async Task<ActionResult<ReleaseFilterRuleDto>> Create([FromBody] ReleaseFilterRuleDto dto)
    {
        var rule = new ReleaseFilterRule
        {
            Id = dto.Id == Guid.Empty ? Guid.NewGuid() : dto.Id,
            Name = dto.Name,
            Field = dto.Field,
            Operator = dto.Operator,
            Value = dto.Value,
            Action = dto.Action,
            Score = dto.Score,
            Order = dto.Order,
            Enabled = dto.Enabled,
            Provider = dto.Provider,
        };

        unitOfWork.ReleaseFilterRuleRepository.Add(rule);
        await unitOfWork.CommitAsync(HttpContext.RequestAborted);
        filterEngine.Invalidate();

        return Ok(await unitOfWork.ReleaseFilterRuleRepository.GetDtoById(rule.Id, HttpContext.RequestAborted));
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] ReleaseFilterRuleDto dto)
    {
        var rule = await unitOfWork.ReleaseFilterRuleRepository.GetById(id, HttpContext.RequestAborted);
        if (rule == null) return NotFound();

        rule.Name = dto.Name;
        rule.Field = dto.Field;
        rule.Operator = dto.Operator;
        rule.Value = dto.Value;
        rule.Action = dto.Action;
        rule.Score = dto.Score;
        rule.Order = dto.Order;
        rule.Enabled = dto.Enabled;
        rule.Provider = dto.Provider;

        unitOfWork.ReleaseFilterRuleRepository.Update(rule);
        await unitOfWork.CommitAsync(HttpContext.RequestAborted);
        filterEngine.Invalidate();

        return Ok();
    }

    [HttpPatch("{id:guid}")]
    public async Task<IActionResult> Patch(Guid id, [FromBody] ReleaseFilterRulePatchDto patch)
    {
        var rule = await unitOfWork.ReleaseFilterRuleRepository.GetById(id, HttpContext.RequestAborted);
        if (rule == null) return NotFound();

        if (patch.Name != null) rule.Name = patch.Name;
        if (patch.Field != null) rule.Field = patch.Field.Value;
        if (patch.Operator != null) rule.Operator = patch.Operator.Value;
        if (patch.Value != null) rule.Value = patch.Value;
        if (patch.Action != null) rule.Action = patch.Action.Value;
        if (patch.Score != null) rule.Score = patch.Score.Value;
        if (patch.Order != null) rule.Order = patch.Order.Value;
        if (patch.Enabled != null) rule.Enabled = patch.Enabled.Value;
        if (patch.ClearProvider) rule.Provider = null;
        else if (patch.Provider != null) rule.Provider = patch.Provider.Value;

        unitOfWork.ReleaseFilterRuleRepository.Update(rule);
        await unitOfWork.CommitAsync(HttpContext.RequestAborted);
        filterEngine.Invalidate();

        return Ok();
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var rule = await unitOfWork.ReleaseFilterRuleRepository.GetById(id, HttpContext.RequestAborted);
        if (rule == null) return NotFound();

        unitOfWork.ReleaseFilterRuleRepository.Remove(rule);
        await unitOfWork.CommitAsync(HttpContext.RequestAborted);
        filterEngine.Invalidate();

        return Ok();
    }

    [HttpGet("form")]
    public ActionResult<FormDefinition> GetForm()
    {
        return Ok(filterEngine.GetRuleForm());
    }

    [HttpGet("fields")]
    public ActionResult<List<ReleaseFilterFieldInfo>> GetFields()
    {
        return Ok(filterEngine.GetFieldInfos());
    }

    [HttpGet("decisions")]
    public async Task<ActionResult<List<ReleaseDecisionDto>>> GetDecisions([FromQuery] Provider provider, [FromQuery] string releaseId)
    {
        var decisions = await unitOfWork.ReleaseDecisionRepository.GetForRelease(provider, releaseId, HttpContext.RequestAborted);
        var dtos = decisions.ConvertAll(d => new ReleaseDecisionDto
        {
            Id = d.Id,
            Provider = d.Provider,
            ReleaseId = d.ReleaseId,
            Status = d.Status,
            Score = d.Score,
            Reason = d.Reason,
            RuleId = d.RuleId,
            CreatedUtc = d.CreatedUtc,
        });

        return Ok(dtos);
    }
}
