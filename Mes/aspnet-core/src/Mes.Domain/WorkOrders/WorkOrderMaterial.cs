using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Mes.WorkOrders;

/// <summary>
/// 工单领料明细（数据库设计.md §4.11，对应表 app_work_order_materials）。
/// 聚合内子实体：只能经 <see cref="WorkOrder"/> 访问与修改。
/// 剩余应领数量 remaining_qty 不落库，为 required_qty - issued_qty 计算属性。
/// </summary>
public class WorkOrderMaterial : FullAuditedEntity<Guid>, IMultiTenant
{
    /// <summary>租户 ID，与所属工单一致。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>所属工单，外键指向 app_work_orders.id（CASCADE）。</summary>
    public Guid WorkOrderId { get; private set; }

    /// <summary>来源 BOM 明细行（app_bom_lines.id，RESTRICT），用于追溯展开依据。</summary>
    public Guid BomLineId { get; private set; }

    /// <summary>领用物料（app_materials.id，RESTRICT）。</summary>
    public Guid MaterialId { get; private set; }

    /// <summary>应领数量 = BOM 用量 × 计划产量 × (1 + 损耗率)，numeric(18,4)。</summary>
    public decimal RequiredQty { get; private set; }

    /// <summary>已领数量，numeric(18,4)，默认 0。</summary>
    public decimal IssuedQty { get; private set; }

    /// <summary>剩余应领数量，计算属性不落库。</summary>
    public decimal RemainingQty => RequiredQty - IssuedQty;

    protected WorkOrderMaterial()
    {
    }

    internal WorkOrderMaterial(Guid id, Guid workOrderId, Guid bomLineId, Guid materialId, decimal requiredQty)
        : base(id)
    {
        WorkOrderId = workOrderId;
        BomLineId = bomLineId;
        MaterialId = materialId;
        RequiredQty = requiredQty;
        IssuedQty = 0m;
    }

    /// <summary>累加已领数量；数量合法性与不超领由聚合根校验。</summary>
    internal void AddIssuedQty(decimal issueQty)
    {
        if (issueQty <= 0m)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.IssueQtyInvalid)
                .WithData("value", issueQty);
        }

        IssuedQty += issueQty;
    }
}
