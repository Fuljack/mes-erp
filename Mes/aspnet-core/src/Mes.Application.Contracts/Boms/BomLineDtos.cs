using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Mes.Boms;

/// <summary>
/// BOM 明细行数据传输对象（API规范.md §8.2）。
/// </summary>
public class BomLineDto
{
    /// <summary>明细行主键。</summary>
    public Guid Id { get; set; }

    /// <summary>所属 BOM 头。</summary>
    public Guid HeaderId { get; set; }

    /// <summary>子件物料 ID。</summary>
    public Guid ChildMaterialId { get; set; }

    /// <summary>子件物料编码，由应用层补齐。</summary>
    public string? ChildMaterialCode { get; set; }

    /// <summary>子件物料名称，由应用层补齐。</summary>
    public string? ChildMaterialName { get; set; }

    /// <summary>子件计量单位，由应用层补齐。</summary>
    public string? ChildMaterialUnit { get; set; }

    /// <summary>单位用量：每 1 个父件消耗多少子件，保留 4 位小数。</summary>
    public decimal Quantity { get; set; }

    /// <summary>损耗率，0.0500 表示 5%。</summary>
    public decimal LossRate { get; set; }

    /// <summary>层级，1 为直接子件。</summary>
    public int BomLevel { get; set; }
}

/// <summary>
/// 新增明细行的请求体（API规范.md §8.2：POST /bom-headers/{id}/lines）。
/// </summary>
public class CreateBomLineDto
{
    /// <summary>子件物料 ID，必填且必须存在，不得为父件本身。</summary>
    public Guid ChildMaterialId { get; set; }

    /// <summary>单位用量，必须大于 0。</summary>
    public decimal Quantity { get; set; }

    /// <summary>损耗率，取值 0~1。</summary>
    public decimal LossRate { get; set; }

    /// <summary>层级，默认 1（直接子件）。</summary>
    public int BomLevel { get; set; } = 1;
}

/// <summary>
/// 明细批量新增的请求体：一次提交多行，整体成功或整体回滚。
/// </summary>
public class CreateBomLinesDto
{
    /// <summary>待新增的明细行集合。</summary>
    public List<CreateBomLineDto> Items { get; set; } = new();
}

/// <summary>
/// 修改明细行的请求体（行内改用量 / 损耗率 / 层级）。
/// </summary>
public class UpdateBomLineDto
{
    /// <summary>单位用量，必须大于 0。</summary>
    public decimal Quantity { get; set; }

    /// <summary>损耗率，取值 0~1。</summary>
    public decimal LossRate { get; set; }

    /// <summary>层级，必须为正整数。</summary>
    public int BomLevel { get; set; } = 1;
}
