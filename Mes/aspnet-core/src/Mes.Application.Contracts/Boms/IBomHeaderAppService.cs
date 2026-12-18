using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Mes.Boms;

/// <summary>
/// BOM 头应用服务契约（API规范.md §8.2：/api/app/bom-headers）。
/// </summary>
public interface IBomHeaderAppService : IApplicationService
{
    /// <summary>分页查询 BOM 头列表，支持 Filter / productMaterialId / status 过滤与 Sorting 排序。</summary>
    Task<PagedResultDto<BomHeaderDto>> GetListAsync(GetBomHeadersInput input);

    /// <summary>按主键获取 BOM 头详情（含明细行）。</summary>
    Task<BomHeaderDto> GetAsync(Guid id);

    /// <summary>新建 BOM 头，默认 Draft；父件物料不存在或版本号重复时返回业务错误。</summary>
    Task<BomHeaderDto> CreateAsync(CreateUpdateBomHeaderDto input);

    /// <summary>修改 BOM 头；仅 Draft 可改，否则返回 Mes:Bom:NotEditable（T-BOM-08）。</summary>
    Task<BomHeaderDto> UpdateAsync(Guid id, CreateUpdateBomHeaderDto input);

    /// <summary>删除 BOM 头；仅 Draft 可删，非 Draft 请先作废。</summary>
    Task DeleteAsync(Guid id);

    /// <summary>提交审批：Draft → PendingApproval，至少需一条明细。</summary>
    Task<BomHeaderDto> SubmitAsync(Guid id);

    /// <summary>审批通过：PendingApproval → Approved，同产品已有生效版本时返回 Mes:Bom:ApprovedVersionConflict。</summary>
    Task<BomHeaderDto> ApproveAsync(Guid id);

    /// <summary>审批驳回：PendingApproval → Draft（D-M2-2）。</summary>
    Task<BomHeaderDto> RejectAsync(Guid id);

    /// <summary>作废：非终态 → Voided。</summary>
    Task<BomHeaderDto> CancelAsync(Guid id);

    /// <summary>多级展开：返回按物料聚合的用量清单（按头 id 展开不校验生效状态，D-M2-6）。</summary>
    Task<BomExpansionDto> ExpandAsync(Guid id, ExpandBomHeaderInput input);
}
