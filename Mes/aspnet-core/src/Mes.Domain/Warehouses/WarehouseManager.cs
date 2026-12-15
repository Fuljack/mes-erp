using System;
using System.Threading.Tasks;
using Mes.Materials;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Mes.Warehouses;

/// <summary>
/// 仓库领域服务（M1-S2）。
/// 承担跨聚合业务规则：编码租户内唯一、上级仓库存在性与层级循环校验、删除前的引用检查。
/// </summary>
public class WarehouseManager : DomainService
{
    /// <summary>层级向上追溯的最大深度，防止脏数据导致死循环。</summary>
    private const int MaxHierarchyDepth = 100;

    private readonly IRepository<Warehouse, Guid> _warehouseRepository;
    private readonly IRepository<Material, Guid> _materialRepository;

    public WarehouseManager(
        IRepository<Warehouse, Guid> warehouseRepository,
        IRepository<Material, Guid> materialRepository)
    {
        _warehouseRepository = warehouseRepository;
        _materialRepository = materialRepository;
    }

    /// <summary>新建仓库；上级仓库存在性与层级合法性在此统一校验。</summary>
    public virtual async Task<Warehouse> CreateAsync(string code, string name, string? location = null, Guid? parentId = null)
    {
        await CheckCodeDuplicatedAsync(code);

        var warehouse = new Warehouse(GuidGenerator.Create(), code, name);
        warehouse.SetLocation(location);

        if (parentId.HasValue && parentId.Value != Guid.Empty)
        {
            await ChangeParentAsync(warehouse, parentId);
        }

        return await _warehouseRepository.InsertAsync(warehouse);
    }

    /// <summary>
    /// 校验仓库编码在租户内唯一。
    /// 查询经 ABP 多租户数据过滤器，天然限定当前租户。
    /// </summary>
    public virtual async Task CheckCodeDuplicatedAsync(string code, Guid? excludeId = null)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new BusinessException(MesDomainErrorCodes.Warehouse.CodeRequired);
        }

        var normalizedCode = code.Trim();
        var exists = await _warehouseRepository.FindAsync(
            w => w.Code == normalizedCode && (excludeId == null || w.Id != excludeId.Value)) != null;

        if (exists)
        {
            throw new BusinessException(MesDomainErrorCodes.Warehouse.CodeDuplicated)
                .WithData("code", normalizedCode);
        }
    }

    /// <summary>变更仓库编码，先校验唯一性。</summary>
    public virtual async Task ChangeCodeAsync(Warehouse warehouse, string code)
    {
        Check.NotNull(warehouse, nameof(warehouse));

        await CheckCodeDuplicatedAsync(code, warehouse.Id);
        warehouse.SetCode(code);
    }

    /// <summary>
    /// 设置上级仓库：拒绝自引用、上级不存在、以及形成层级循环。
    /// 传入 null 或 Guid.Empty 表示置为顶级仓库。
    /// </summary>
    public virtual async Task ChangeParentAsync(Warehouse warehouse, Guid? parentId)
    {
        Check.NotNull(warehouse, nameof(warehouse));

        if (parentId == Guid.Empty)
        {
            parentId = null;
        }

        if (!parentId.HasValue)
        {
            warehouse.SetParent(null);
            return;
        }

        // 聚合内自引用校验
        warehouse.SetParent(parentId);

        await EnsureParentExistsAsync(parentId.Value);
        await EnsureNoHierarchyCycleAsync(warehouse.Id, parentId.Value);

        warehouse.SetParent(parentId);
    }

    /// <summary>校验上级仓库存在。</summary>
    public virtual async Task EnsureParentExistsAsync(Guid parentId)
    {
        var exists = await _warehouseRepository.FindAsync(w => w.Id == parentId) != null;
        if (!exists)
        {
            throw new BusinessException(MesDomainErrorCodes.Warehouse.ParentNotFound)
                .WithData("parentId", parentId);
        }
    }

    /// <summary>
    /// 层级循环校验：从目标上级沿 parent_id 向上追溯，
    /// 若遇到自身则说明会形成环（A→B→A）。
    /// </summary>
    public virtual async Task EnsureNoHierarchyCycleAsync(Guid warehouseId, Guid parentId)
    {
        var currentId = parentId;
        var depth = 0;

        while (depth++ < MaxHierarchyDepth)
        {
            if (currentId == warehouseId)
            {
                throw new BusinessException(MesDomainErrorCodes.Warehouse.ParentCircularReference)
                    .WithData("warehouseId", warehouseId)
                    .WithData("parentId", parentId);
            }

            var parent = await _warehouseRepository.FindAsync(w => w.Id == currentId);
            if (parent?.ParentId == null)
            {
                return;
            }

            currentId = parent.ParentId.Value;
        }

        throw new BusinessException(MesDomainErrorCodes.Warehouse.ParentCircularReference)
            .WithData("warehouseId", warehouseId)
            .WithData("parentId", parentId);
    }

    /// <summary>
    /// 删除前校验仓库是否可删：存在下级仓库，或被物料的默认仓库引用时拒绝。
    /// </summary>
    public virtual async Task EnsureCanBeDeletedAsync(Warehouse warehouse)
    {
        Check.NotNull(warehouse, nameof(warehouse));

        var hasChildren = await _warehouseRepository.FindAsync(w => w.ParentId == warehouse.Id) != null;
        if (hasChildren)
        {
            throw new BusinessException(MesDomainErrorCodes.Warehouse.InUse)
                .WithData("code", warehouse.Code);
        }

        var referencedByMaterial = await _materialRepository.FindAsync(m => m.DefaultWarehouseId == warehouse.Id) != null;
        if (referencedByMaterial)
        {
            throw new BusinessException(MesDomainErrorCodes.Warehouse.InUse)
                .WithData("code", warehouse.Code);
        }
    }

    /// <summary>删除仓库（先做引用校验）。</summary>
    public virtual async Task DeleteAsync(Warehouse warehouse)
    {
        await EnsureCanBeDeletedAsync(warehouse);
        await _warehouseRepository.DeleteAsync(warehouse);
    }
}
