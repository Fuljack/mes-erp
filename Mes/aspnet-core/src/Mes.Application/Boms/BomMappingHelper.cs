using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mes.Materials;
using Volo.Abp.Domain.Repositories;

namespace Mes.Boms;

/// <summary>
/// BOM 应用层映射辅助：实体上不存在的物料冗余字段（编码 / 名称 / 单位）在应用层一次查库批量补齐，
/// 避免逐行查询造成 N+1。
/// </summary>
internal static class BomMappingHelper
{
    /// <summary>按物料 ID 集合批量装载物料，返回 ID → 物料字典（不存在的 ID 不在字典中）。</summary>
    public static async Task<Dictionary<Guid, Material>> LoadMaterialsAsync(
        this IRepository<Material, Guid> materialRepository,
        IEnumerable<Guid> materialIds)
    {
        var ids = materialIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, Material>();
        }

        var materials = await materialRepository.GetListAsync(m => ids.Contains(m.Id));
        return materials.ToDictionary(m => m.Id, m => m);
    }

    /// <summary>映射明细行并补齐子件物料冗余字段。</summary>
    public static BomLineDto MapLine(
        this MesApplicationMappers mappers,
        BomLine line,
        IReadOnlyDictionary<Guid, Material> materials)
    {
        var dto = mappers.MapToBomLineDto(line);

        if (materials.TryGetValue(line.ChildMaterialId, out var material))
        {
            dto.ChildMaterialCode = material.Code;
            dto.ChildMaterialName = material.Name;
            dto.ChildMaterialUnit = material.Unit;
        }

        return dto;
    }
}
