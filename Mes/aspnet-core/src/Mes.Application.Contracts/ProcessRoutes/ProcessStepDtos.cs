using System;
using Volo.Abp.Application.Dtos;

namespace Mes.ProcessRoutes;

/// <summary>
/// 工序数据传输对象（API规范.md §8.1 #26 / #27：/api/app/process-routes/{id}/steps）。
/// 工序是 <see cref="ProcessRoute"/> 聚合内的子实体，不存在独立资源，因此 DTO 归属工艺路线模块。
/// </summary>
public class ProcessStepDto
{
    /// <summary>工序主键。</summary>
    public Guid Id { get; set; }

    /// <summary>所属工艺路线主键。</summary>
    public Guid RouteId { get; set; }

    /// <summary>工序序号，同一路线内唯一，正整数。</summary>
    public int SequenceNo { get; set; }

    /// <summary>工序名称。</summary>
    public string StepName { get; set; } = string.Empty;

    /// <summary>标准工时，保留 2 位小数。</summary>
    public decimal? StandardHours { get; set; }
}

/// <summary>
/// 追加工序的请求体（API规范.md §8.1 #27）。
/// </summary>
public class CreateUpdateProcessStepDto
{
    /// <summary>
    /// 工序序号；客户端可指定（D15：与既有工序序号冲突时返回 Mes:ProcessStep:SequenceDuplicated），
    /// 不传时由领域层取当前最大序号 +1。
    /// </summary>
    public int? SequenceNo { get; set; }

    /// <summary>工序名称，必填。</summary>
    public string StepName { get; set; } = string.Empty;

    /// <summary>标准工时，不得为负数。</summary>
    public decimal? StandardHours { get; set; }
}
