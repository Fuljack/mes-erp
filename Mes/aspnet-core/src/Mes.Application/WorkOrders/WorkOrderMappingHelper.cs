using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mes.Boms;
using Mes.ProductionLines;
using Mes.ProcessRoutes;
using Volo.Abp.Domain.Repositories;

namespace Mes.WorkOrders;

/// <summary>
/// 工单应用层映射辅助：工单实体只存产品物料、BOM 版本、路线与产线的 ID，
/// 详情需要展示的名称与版本号在此一次批量查库补齐，避免逐行查询造成 N+1。
/// 物料侧直接复用 <c>Mes.Boms.BomMappingHelper.LoadMaterialsAsync</c>，此处只补充路线、产线与 BOM 头。
/// </summary>
internal static class WorkOrderMappingHelper
{
    /// <summary>按 ID 集合批量装载产线，返回 ID → 产线字典（不存在的 ID 不在字典中）。</summary>
    public static async Task<Dictionary<Guid, ProductionLine>> LoadProductionLinesAsync(
        this IRepository<ProductionLine, Guid> productionLineRepository,
        IEnumerable<Guid?> lineIds)
    {
        var ids = lineIds.Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, ProductionLine>();
        }

        var lines = await productionLineRepository.GetListAsync(line => ids.Contains(line.Id));
        return lines.ToDictionary(line => line.Id, line => line);
    }

    /// <summary>按 ID 集合批量装载工艺路线（含工序，用于回填报工记录工序名称），返回 ID → 路线字典。</summary>
    public static async Task<Dictionary<Guid, ProcessRoute>> LoadRoutesAsync(
        this IRepository<ProcessRoute, Guid> processRouteRepository,
        IEnumerable<Guid?> routeIds)
    {
        var ids = routeIds.Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, ProcessRoute>();
        }

        var routes = await processRouteRepository.GetListAsync(route => ids.Contains(route.Id), includeDetails: true);
        return routes.ToDictionary(route => route.Id, route => route);
    }

    /// <summary>按 ID 集合批量装载 BOM 头（只取版本号，不需要明细），返回 ID → BOM 头字典。</summary>
    public static async Task<Dictionary<Guid, BomHeader>> LoadBomHeadersAsync(
        this IRepository<BomHeader, Guid> bomHeaderRepository,
        IEnumerable<Guid> bomHeaderIds)
    {
        var ids = bomHeaderIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, BomHeader>();
        }

        var headers = await bomHeaderRepository.GetListAsync(header => ids.Contains(header.Id));
        return headers.ToDictionary(header => header.Id, header => header);
    }
}
