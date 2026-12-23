using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Mes.WorkOrders;

/// <summary>
/// 工单应用服务契约（API规范.md §8.3：<c>/api/app/work-orders</c>，D-M3-2 沿用 §8.2 路径形态）。
/// 动词端点按 D-M3-5 收敛为 release / cancel / close / issue / report / complete，不再提供 submit。
/// </summary>
public interface IWorkOrderAppService : IApplicationService
{
    /// <summary>分页查询工单列表，支持 Filter / status / lineId / 计划开始日期区间过滤与 Sorting 排序。</summary>
    Task<PagedResultDto<WorkOrderDto>> GetListAsync(GetWorkOrdersInput input);

    /// <summary>按主键获取工单详情（含领料明细与报工记录）。</summary>
    Task<WorkOrderDto> GetAsync(Guid id);

    /// <summary>按工单获取领料明细清单。</summary>
    Task<List<WorkOrderMaterialDto>> GetMaterialsAsync(Guid id);

    /// <summary>创建工单：取号、查重、取生效 BOM 版本并展开生成领料明细，初始状态 Created。</summary>
    Task<WorkOrderDto> CreateAsync(CreateWorkOrderDto input);

    /// <summary>下达工单：Created → Released，同时校验锁定的 BOM 版本仍为 Approved（D-M3-3）。</summary>
    Task<WorkOrderDto> ReleaseAsync(Guid id);

    /// <summary>取消工单：非终态 → Cancelled；Completed 请先走完工入库冲销（T-WO-04）。</summary>
    Task<WorkOrderDto> CancelAsync(Guid id);

    /// <summary>关闭工单：Completed → Closed，终态归档。</summary>
    Task<WorkOrderDto> CloseAsync(Guid id);

    /// <summary>领料确认：按物料累加已领数量，首次领料自动由 Released 进入 InProgress。</summary>
    Task<WorkOrderDto> IssueAsync(Guid id, IssueWorkOrderDto input);

    /// <summary>报工：按工序或整体归集工时与产量并回写工单进度，首次报工自动进入 InProgress。</summary>
    Task<WorkOrderDto> ReportAsync(Guid id, ReportWorkOrderDto input);

    /// <summary>完工入库：校验工序报工、产量阈值与领料核销，通过后 Completed；并在同一工作单元内按入参仓库入库（D-M4-17）。</summary>
    Task<WorkOrderDto> CompleteAsync(Guid id, CompleteWorkOrderDto input);
}
