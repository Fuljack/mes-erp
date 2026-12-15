using Mes.Materials;
using Mes.ProcessRoutes;
using Mes.ProductionLines;
using Mes.Warehouses;
using Mes.Workshops;
using Riok.Mapperly.Abstractions;
using Volo.Abp.Mapperly;

namespace Mes;

/// <summary>
/// 应用层对象映射配置，基于 Mapperly 源生成（docs/模块化开发步骤确认.md §2 S3 门禁要求）。
/// 约定：只映射 DTO 声明的成员，实体侧多出的成员（ExtraProperties、ConcurrencyStamp 等）忽略。
/// </summary>
[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public partial class MesApplicationMappers
{
    /// <summary>物料实体映射为物料 DTO。</summary>
    public partial MaterialDto MapToMaterialDto(Material material);

    /// <summary>仓库实体映射为仓库 DTO。</summary>
    public partial WarehouseDto MapToWarehouseDto(Warehouse warehouse);

    /// <summary>车间实体映射为车间 DTO。</summary>
    public partial WorkshopDto MapToWorkshopDto(Workshop workshop);

    /// <summary>产线实体映射为产线 DTO。</summary>
    public partial ProductionLineDto MapToProductionLineDto(ProductionLine productionLine);

    /// <summary>工艺路线实体映射为工艺路线 DTO。</summary>
    public partial ProcessRouteDto MapToProcessRouteDto(ProcessRoute processRoute);

    /// <summary>工序实体映射为工序 DTO。</summary>
    public partial ProcessStepDto MapToProcessStepDto(ProcessStep processStep);
}
