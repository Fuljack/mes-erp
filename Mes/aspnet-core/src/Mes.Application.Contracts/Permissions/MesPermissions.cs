namespace Mes.Permissions;

/// <summary>
/// MES 权限点定义（API规范.md §6.3 命名规范：Mes.{资源}.{动作}）。
/// </summary>
public static class MesPermissions
{
    /// <summary>权限点根组名。</summary>
    public const string GroupName = "Mes";

    /// <summary>物料权限点。</summary>
    public static class Materials
    {
        /// <summary>物料查询（列表与详情）。</summary>
        public const string Default = GroupName + ".Materials";

        /// <summary>物料新增。</summary>
        public const string Create = Default + ".Create";

        /// <summary>物料修改。</summary>
        public const string Update = Default + ".Update";

        /// <summary>物料删除。</summary>
        public const string Delete = Default + ".Delete";
    }

    /// <summary>仓库权限点。</summary>
    public static class Warehouses
    {
        /// <summary>仓库查询（列表与详情）。</summary>
        public const string Default = GroupName + ".Warehouses";

        /// <summary>仓库新增、修改、删除。</summary>
        public const string Manage = Default + ".Manage";
    }

    /// <summary>工艺路线权限点。</summary>
    public static class ProcessRoutes
    {
        /// <summary>工艺路线与工序查询。</summary>
        public const string Default = GroupName + ".ProcessRoutes";

        /// <summary>工艺路线与工序新增、修改、删除。</summary>
        public const string Manage = Default + ".Manage";
    }

    /// <summary>车间权限点。</summary>
    public static class Workshops
    {
        /// <summary>车间查询（列表与详情）。</summary>
        public const string Default = GroupName + ".Workshops";

        /// <summary>车间新增、修改、删除。</summary>
        public const string Manage = Default + ".Manage";
    }

    /// <summary>产线权限点。</summary>
    public static class ProductionLines
    {
        /// <summary>产线查询（列表与详情）。</summary>
        public const string Default = GroupName + ".ProductionLines";

        /// <summary>产线新增、修改、删除。</summary>
        public const string Manage = Default + ".Manage";
    }

    /// <summary>BOM 权限点（API规范.md §6.3）。</summary>
    public static class Boms
    {
        /// <summary>BOM 查询：列表、详情、明细查看、多级展开试算。</summary>
        public const string Default = GroupName + ".Boms";

        /// <summary>BOM 维护与审批：新建、修改、删除、明细维护、提交/审批/驳回/作废。</summary>
        public const string Manage = Default + ".Manage";
    }

    /// <summary>工单权限点（API规范.md §6.3，M3）。</summary>
    public static class WorkOrders
    {
        /// <summary>工单查询：列表、详情、领料明细查看。</summary>
        public const string Default = GroupName + ".WorkOrders";

        /// <summary>工单管理：创建、下达、报工、关闭、取消。</summary>
        public const string Manage = Default + ".Manage";
    }

    /// <summary>生产执行权限点（API规范.md §6.3，M3 车间接单侧动作）。</summary>
    public static class Production
    {
        /// <summary>生产执行根权限点：领料与完工入库执行。</summary>
        public const string Default = GroupName + ".Production";

        /// <summary>生产执行：领料确认（issue）与完工入库（complete）。</summary>
        public const string Execute = Default + ".Execute";
    }

    /// <summary>库存权限点（API规范.md §6.3，M4-S3，D-M4-6）。</summary>
    public static class Inventories
    {
        /// <summary>库存查询：台账、库存流水、入库记录、出库记录。</summary>
        public const string Default = GroupName + ".Inventories";

        /// <summary>盘点调整：按实盘数量生成盈亏流水。</summary>
        public const string Adjust = Default + ".Adjust";
    }
}
