using Mes.Localization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;

namespace Mes.Permissions;

/// <summary>
/// 权限点注册（API规范.md §6.3：M1 基础数据 12 个 + M2 BOM 2 个 + M3 工单与生产执行 5 个
/// + M4 库存 2 个，共 21 个，D-M4-6）。
/// </summary>
public class MesPermissionDefinitionProvider : PermissionDefinitionProvider
{
    /// <inheritdoc />
    public override void Define(IPermissionDefinitionContext context)
    {
        var myGroup = context.AddGroup(MesPermissions.GroupName, L("Permission:Mes"));

        var materials = myGroup.AddPermission(MesPermissions.Materials.Default, L("Permission:Materials"));
        materials.AddChild(MesPermissions.Materials.Create, L("Permission:Materials.Create"));
        materials.AddChild(MesPermissions.Materials.Update, L("Permission:Materials.Update"));
        materials.AddChild(MesPermissions.Materials.Delete, L("Permission:Materials.Delete"));

        var warehouses = myGroup.AddPermission(MesPermissions.Warehouses.Default, L("Permission:Warehouses"));
        warehouses.AddChild(MesPermissions.Warehouses.Manage, L("Permission:Warehouses.Manage"));

        var processRoutes = myGroup.AddPermission(MesPermissions.ProcessRoutes.Default, L("Permission:ProcessRoutes"));
        processRoutes.AddChild(MesPermissions.ProcessRoutes.Manage, L("Permission:ProcessRoutes.Manage"));

        var workshops = myGroup.AddPermission(MesPermissions.Workshops.Default, L("Permission:Workshops"));
        workshops.AddChild(MesPermissions.Workshops.Manage, L("Permission:Workshops.Manage"));

        var productionLines = myGroup.AddPermission(MesPermissions.ProductionLines.Default, L("Permission:ProductionLines"));
        productionLines.AddChild(MesPermissions.ProductionLines.Manage, L("Permission:ProductionLines.Manage"));

        var boms = myGroup.AddPermission(MesPermissions.Boms.Default, L("Permission:Boms"));
        boms.AddChild(MesPermissions.Boms.Manage, L("Permission:Boms.Manage"));

        var workOrders = myGroup.AddPermission(MesPermissions.WorkOrders.Default, L("Permission:WorkOrders"));
        workOrders.AddChild(MesPermissions.WorkOrders.Manage, L("Permission:WorkOrders.Manage"));

        var production = myGroup.AddPermission(MesPermissions.Production.Default, L("Permission:Production"));
        production.AddChild(MesPermissions.Production.Execute, L("Permission:Production.Execute"));

        var inventories = myGroup.AddPermission(MesPermissions.Inventories.Default, L("Permission:Inventories"));
        inventories.AddChild(MesPermissions.Inventories.Adjust, L("Permission:Inventories.Adjust"));
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<MesResource>(name);
    }
}
