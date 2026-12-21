using System;
using System.Linq;
using System.Threading.Tasks;
using Mes.Boms;
using Mes.ProcessRoutes;
using Mes.Warehouses;
using Mes.WorkOrders;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Mes.Materials;

/// <summary>
/// 物料领域服务（M1-S2）。
/// 承担跨聚合的业务规则：编码租户内唯一、默认仓库存在性、删除前的引用检查。
/// 聚合内部的字段级校验由 <see cref="Material"/> 自身负责。
/// </summary>
public class MaterialManager : DomainService
{
    private readonly IRepository<Material, Guid> _materialRepository;
    private readonly IRepository<Warehouse, Guid> _warehouseRepository;
    private readonly IRepository<ProcessRoute, Guid> _processRouteRepository;
    private readonly IRepository<BomHeader, Guid> _bomHeaderRepository;
    private readonly IRepository<WorkOrder, Guid> _workOrderRepository;

    public MaterialManager(
        IRepository<Material, Guid> materialRepository,
        IRepository<Warehouse, Guid> warehouseRepository,
        IRepository<ProcessRoute, Guid> processRouteRepository,
        IRepository<BomHeader, Guid> bomHeaderRepository,
        IRepository<WorkOrder, Guid> workOrderRepository)
    {
        _materialRepository = materialRepository;
        _warehouseRepository = warehouseRepository;
        _processRouteRepository = processRouteRepository;
        _bomHeaderRepository = bomHeaderRepository;
        _workOrderRepository = workOrderRepository;
    }

    /// <summary>
    /// 新建物料。编码唯一性先经领域校验，再由数据库唯一索引 uk_materials_tenant_code 兜底。
    /// </summary>
    public virtual async Task<Material> CreateAsync(
        string code,
        string name,
        string unit,
        MaterialCategory? category = null,
        string? spec = null,
        Guid? defaultWarehouseId = null,
        decimal safetyStockQty = 0)
    {
        await CheckCodeDuplicatedAsync(code);
        await CheckDefaultWarehouseExistsAsync(defaultWarehouseId);

        var material = new Material(GuidGenerator.Create(), code, name, unit);
        material.ChangeSpecification(spec);
        material.ChangeCategory(category);
        material.ChangeSafetyStock(safetyStockQty);
        material.SetDefaultWarehouse(defaultWarehouseId);

        return await _materialRepository.InsertAsync(material);
    }

    /// <summary>
    /// 校验物料编码在租户内唯一（M1-S2 验收项 1）。
    /// 查询经 ABP 多租户数据过滤器，天然限定当前租户（宿主租户对应 tenant_id IS NULL）。
    /// </summary>
    /// <param name="code">待校验的物料编码。</param>
    /// <param name="excludeId">修改场景下排除自身。</param>
    public virtual async Task CheckCodeDuplicatedAsync(string code, Guid? excludeId = null)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new BusinessException(MesDomainErrorCodes.Material.CodeRequired);
        }

        var normalizedCode = code.Trim();
        var exists = await _materialRepository.FindAsync(
            m => m.Code == normalizedCode && (excludeId == null || m.Id != excludeId.Value)) != null;

        if (exists)
        {
            throw new BusinessException(MesDomainErrorCodes.Material.CodeDuplicated)
                .WithData("code", normalizedCode);
        }
    }

    /// <summary>变更物料编码，先校验唯一性再落到聚合。</summary>
    public virtual async Task ChangeCodeAsync(Material material, string code)
    {
        Check.NotNull(material, nameof(material));

        await CheckCodeDuplicatedAsync(code, material.Id);
        material.SetCode(code);
    }

    /// <summary>修改物料基础信息（名称/规格/单位/类别），保持聚合内校验口径。</summary>
    public virtual Task ChangeBasicInfoAsync(
        Material material,
        string name,
        string? spec,
        string unit,
        MaterialCategory? category)
    {
        Check.NotNull(material, nameof(material));

        material.ChangeBasicInfo(name, spec, unit, category);
        return Task.CompletedTask;
    }

    /// <summary>设置物料默认仓库，仓库必须存在。</summary>
    public virtual async Task SetDefaultWarehouseAsync(Material material, Guid? warehouseId)
    {
        Check.NotNull(material, nameof(material));

        await CheckDefaultWarehouseExistsAsync(warehouseId);
        material.SetDefaultWarehouse(warehouseId);
    }

    /// <summary>校验默认仓库存在；为空则跳过。</summary>
    public virtual async Task CheckDefaultWarehouseExistsAsync(Guid? warehouseId)
    {
        if (!warehouseId.HasValue || warehouseId.Value == Guid.Empty)
        {
            return;
        }

        var exists = await _warehouseRepository.FindAsync(w => w.Id == warehouseId.Value) != null;
        if (!exists)
        {
            throw new BusinessException(MesDomainErrorCodes.Material.DefaultWarehouseNotFound)
                .WithData("warehouseId", warehouseId.Value);
        }
    }

    /// <summary>
    /// 删除前校验物料是否被引用（M1-S2 单一出口）。
    /// 已接入：工艺路线 product_material_id（M1-S2）、BOM 头 product_material_id 与 BOM 明细
    /// child_material_id（M2-S2 回补）、工单 product_material_id 与工单领料明细 material_id
    /// （M3-S2 回补，回归 1.1.10）。
    /// </summary>
    public virtual async Task EnsureCanBeDeletedAsync(Material material)
    {
        Check.NotNull(material, nameof(material));

        var referencedByRoute = await _processRouteRepository.FindAsync(r => r.ProductMaterialId == material.Id) != null;
        if (referencedByRoute)
        {
            throw new BusinessException(MesDomainErrorCodes.Material.InUse)
                .WithData("code", material.Code);
        }

        // 作为 BOM 父件（产品）被引用
        var referencedAsProduct = await _bomHeaderRepository.FindAsync(h => h.ProductMaterialId == material.Id) != null;
        if (referencedAsProduct)
        {
            throw new BusinessException(MesDomainErrorCodes.Material.InUse)
                .WithData("code", material.Code)
                .WithData("referencedBy", "BomHeader.ProductMaterialId");
        }

        // 作为 BOM 子件被引用
        var referencedAsChild = await _bomHeaderRepository.FindAsync(
            h => h.Lines.Any(l => l.ChildMaterialId == material.Id)) != null;
        if (referencedAsChild)
        {
            throw new BusinessException(MesDomainErrorCodes.Material.InUse)
                .WithData("code", material.Code)
                .WithData("referencedBy", "BomLine.ChildMaterialId");
        }

        // 作为工单产品被引用
        var referencedAsWorkOrderProduct = await _workOrderRepository.FindAsync(
            w => w.ProductMaterialId == material.Id) != null;
        if (referencedAsWorkOrderProduct)
        {
            throw new BusinessException(MesDomainErrorCodes.Material.InUse)
                .WithData("code", material.Code)
                .WithData("referencedBy", "WorkOrder.ProductMaterialId");
        }

        // 作为工单领料明细物料被引用
        var referencedByWorkOrderMaterial = await _workOrderRepository.FindAsync(
            w => w.Materials.Any(m => m.MaterialId == material.Id)) != null;
        if (referencedByWorkOrderMaterial)
        {
            throw new BusinessException(MesDomainErrorCodes.Material.InUse)
                .WithData("code", material.Code)
                .WithData("referencedBy", "WorkOrderMaterial.MaterialId");
        }
    }

    /// <summary>删除物料（先做引用校验）。</summary>
    public virtual async Task DeleteAsync(Material material)
    {
        await EnsureCanBeDeletedAsync(material);
        await _materialRepository.DeleteAsync(material);
    }
}
