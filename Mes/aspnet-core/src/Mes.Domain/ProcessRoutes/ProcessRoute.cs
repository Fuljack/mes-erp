using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Mes.ProcessRoutes;

/// <summary>
/// 工艺路线（数据库设计.md §4.6，对应表 app_process_routes）。
/// 聚合根：必须绑定到具体产品物料，同一物料允许存在多条路线；
/// 工序 ProcessStep 为本聚合内子实体，只能经本聚合根访问与修改。
/// </summary>
public class ProcessRoute : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    private readonly List<ProcessStep> _steps = new();

    /// <summary>租户 ID，NULL 表示宿主数据。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>路线所属产品物料，外键指向 app_materials.id（RESTRICT）。</summary>
    public Guid ProductMaterialId { get; set; }

    /// <summary>路线名称，租户内唯一（uk_routes_tenant_name）。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>路线说明。</summary>
    public string? Description { get; set; }

    /// <summary>聚合内工序集合，序号在路线内唯一且升序。</summary>
    public ICollection<ProcessStep> Steps => _steps;

    protected ProcessRoute()
    {
    }

    public ProcessRoute(Guid id, Guid productMaterialId, string name)
        : base(id)
    {
        SetProductMaterial(productMaterialId);
        ChangeName(name);
    }

    /// <summary>
    /// 绑定产品物料（必填）。M1-S2 工艺路线产品关联约束：
    /// 空 Guid 直接拒绝；物料是否真实存在由 ProcessRouteManager 校验。
    /// </summary>
    public virtual void SetProductMaterial(Guid productMaterialId)
    {
        if (productMaterialId == Guid.Empty)
        {
            throw new BusinessException(MesDomainErrorCodes.ProcessRoute.ProductMaterialRequired);
        }

        ProductMaterialId = productMaterialId;
    }

    /// <summary>修改路线名称，不允许为空。</summary>
    public virtual void ChangeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BusinessException(MesDomainErrorCodes.ProcessRoute.NameRequired);
        }

        Name = name.Trim();
    }

    /// <summary>修改路线说明，空白视为未填写。</summary>
    public virtual void SetDescription(string? description)
    {
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
    }

    /// <summary>按序号升序返回工序，用于 API 输出（需求文档 §10.3）。</summary>
    public virtual IReadOnlyList<ProcessStep> GetOrderedSteps()
    {
        return _steps.OrderBy(s => s.SequenceNo).ToList();
    }

    /// <summary>
    /// 新增工序。序号必须为正整数且在路线内唯一（uk_steps_route_seq 的领域层前置校验）。
    /// </summary>
    public virtual ProcessStep AddStep(Guid stepId, int sequenceNo, string stepName, decimal? standardHours = null)
    {
        EnsureSequenceNoValid(sequenceNo);
        EnsureSequenceNoUnique(sequenceNo);
        EnsureStepNameValid(stepName);
        EnsureStandardHoursValid(standardHours);

        var step = new ProcessStep(stepId, Id, sequenceNo, stepName.Trim()) { StandardHours = standardHours };
        _steps.Add(step);
        return step;
    }

    /// <summary>移除工序；工序不存在时抛出业务异常。</summary>
    public virtual void RemoveStep(Guid stepId)
    {
        var step = FindStepOrThrow(stepId);
        _steps.Remove(step);
    }

    /// <summary>调整工序序号（路线内保持唯一）。</summary>
    public virtual void ChangeStepSequence(Guid stepId, int newSequenceNo)
    {
        var step = FindStepOrThrow(stepId);

        EnsureSequenceNoValid(newSequenceNo);
        EnsureSequenceNoUnique(newSequenceNo, step.Id);

        step.SequenceNo = newSequenceNo;
    }

    /// <summary>修改工序名称。</summary>
    public virtual void ChangeStepName(Guid stepId, string stepName)
    {
        var step = FindStepOrThrow(stepId);
        EnsureStepNameValid(stepName);
        step.StepName = stepName.Trim();
    }

    /// <summary>修改工序标准工时（精度由数据库 numeric(10,2) 承担）。</summary>
    public virtual void ChangeStepStandardHours(Guid stepId, decimal? standardHours)
    {
        var step = FindStepOrThrow(stepId);
        EnsureStandardHoursValid(standardHours);
        step.StandardHours = standardHours;
    }

    /// <summary>按 ID 查找工序，未找到返回 null。</summary>
    public virtual ProcessStep? FindStep(Guid stepId)
    {
        return _steps.FirstOrDefault(s => s.Id == stepId);
    }

    /// <summary>校验工序序号在路线内唯一；excludeStepId 用于调整序号时排除自身。</summary>
    public virtual void EnsureSequenceNoUnique(int sequenceNo, Guid? excludeStepId = null)
    {
        if (_steps.Any(s => s.SequenceNo == sequenceNo && s.Id != excludeStepId))
        {
            throw new BusinessException(MesDomainErrorCodes.ProcessStep.SequenceDuplicated)
                .WithData("sequenceNo", sequenceNo);
        }
    }

    private ProcessStep FindStepOrThrow(Guid stepId)
    {
        var step = _steps.FirstOrDefault(s => s.Id == stepId);
        if (step == null)
        {
            throw new BusinessException(MesDomainErrorCodes.ProcessStep.NotFound)
                .WithData("stepId", stepId);
        }

        return step;
    }

    private static void EnsureSequenceNoValid(int sequenceNo)
    {
        if (sequenceNo <= 0)
        {
            throw new BusinessException(MesDomainErrorCodes.ProcessStep.SequenceInvalid)
                .WithData("sequenceNo", sequenceNo);
        }
    }

    private static void EnsureStepNameValid(string stepName)
    {
        if (string.IsNullOrWhiteSpace(stepName))
        {
            throw new BusinessException(MesDomainErrorCodes.ProcessStep.StepNameRequired);
        }
    }

    private static void EnsureStandardHoursValid(decimal? standardHours)
    {
        if (standardHours.HasValue && standardHours.Value < 0)
        {
            throw new BusinessException(MesDomainErrorCodes.ProcessStep.StandardHoursNegative)
                .WithData("value", standardHours.Value);
        }
    }
}
