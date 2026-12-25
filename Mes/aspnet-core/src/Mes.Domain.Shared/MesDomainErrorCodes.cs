namespace Mes;

/// <summary>
/// 领域层业务错误码常量。
/// 命名规则遵循 API规范.md §5.3：Mes:{模块}:{场景}，PascalCase。
/// 每个常量值同时作为本地化资源 Key，资源文件位于
/// Mes.Domain.Shared/Localization/Mes/{culture}.json，
/// 因此 BusinessException 直接传入常量即可命中 zh-Hans / en 文案。
/// </summary>
public static class MesDomainErrorCodes
{
    /// <summary>物料相关错误码（M1 基础数据管理）。</summary>
    public static class Material
    {
        /// <summary>物料编码在租户内已存在（409）。</summary>
        public const string CodeDuplicated = "Mes:Material:CodeDuplicated";

        /// <summary>物料已被工艺路线、BOM 或工单引用，禁止删除（409）。</summary>
        public const string InUse = "Mes:Material:InUse";

        /// <summary>物料不存在或已删除（404）。</summary>
        public const string NotFound = "Mes:Material:NotFound";

        /// <summary>物料编码不能为空（400）。</summary>
        public const string CodeRequired = "Mes:Material:CodeRequired";

        /// <summary>物料编码长度超出上限（400）。</summary>
        public const string CodeTooLong = "Mes:Material:CodeTooLong";

        /// <summary>物料名称不能为空（400）。</summary>
        public const string NameRequired = "Mes:Material:NameRequired";

        /// <summary>规格型号长度超出上限（400）。</summary>
        public const string SpecTooLong = "Mes:Material:SpecTooLong";

        /// <summary>计量单位不能为空（400）。</summary>
        public const string UnitRequired = "Mes:Material:UnitRequired";

        /// <summary>安全库存量不允许为负数（400）。</summary>
        public const string SafetyStockNegative = "Mes:Material:SafetyStockNegative";

        /// <summary>指定的默认仓库不存在或已删除（400）。</summary>
        public const string DefaultWarehouseNotFound = "Mes:Material:DefaultWarehouseNotFound";

        /// <summary>物料已被他人修改，并发冲突（409）。</summary>
        public const string ConcurrencyConflict = "Mes:Material:ConcurrencyConflict";
    }

    /// <summary>仓库相关错误码（M1 基础数据管理）。</summary>
    public static class Warehouse
    {
        /// <summary>仓库编码在租户内已存在（409）。</summary>
        public const string CodeDuplicated = "Mes:Warehouse:CodeDuplicated";

        /// <summary>仓库被物料默认仓库、下级仓库、流水或台账引用，禁止删除（409）。</summary>
        public const string InUse = "Mes:Warehouse:InUse";

        /// <summary>仓库不存在或已删除（404）。</summary>
        public const string NotFound = "Mes:Warehouse:NotFound";

        /// <summary>仓库编码不能为空（400）。</summary>
        public const string CodeRequired = "Mes:Warehouse:CodeRequired";

        /// <summary>仓库名称不能为空（400）。</summary>
        public const string NameRequired = "Mes:Warehouse:NameRequired";

        /// <summary>上级仓库不能指向自身（400）。</summary>
        public const string ParentSelfReference = "Mes:Warehouse:ParentSelfReference";

        /// <summary>指定的上级仓库不存在或已删除（400）。</summary>
        public const string ParentNotFound = "Mes:Warehouse:ParentNotFound";

        /// <summary>上级仓库设置会形成父子循环引用（400）。</summary>
        public const string ParentCircularReference = "Mes:Warehouse:ParentCircularReference";
    }

    /// <summary>车间相关错误码（M1 基础数据管理）。</summary>
    public static class Workshop
    {
        /// <summary>车间名称在租户内已存在（409）。</summary>
        public const string NameDuplicated = "Mes:Workshop:NameDuplicated";

        /// <summary>车间不存在或已删除（404）。</summary>
        public const string NotFound = "Mes:Workshop:NotFound";

        /// <summary>车间名称不能为空（400）。</summary>
        public const string NameRequired = "Mes:Workshop:NameRequired";

        /// <summary>车间下仍存在产线，不能删除（409）。</summary>
        public const string InUse = "Mes:Workshop:InUse";
    }

    /// <summary>产线相关错误码（M1 基础数据管理）。</summary>
    public static class ProductionLine
    {
        /// <summary>产线名称在所属车间内已存在（409）。</summary>
        public const string NameDuplicated = "Mes:ProductionLine:NameDuplicated";

        /// <summary>产线名称不能为空（400）。</summary>
        public const string NameRequired = "Mes:ProductionLine:NameRequired";

        /// <summary>产线必须归属车间（400）。</summary>
        public const string WorkshopRequired = "Mes:ProductionLine:WorkshopRequired";

        /// <summary>产线所属车间不存在或已删除（400）。</summary>
        public const string WorkshopNotFound = "Mes:ProductionLine:WorkshopNotFound";

        /// <summary>产线不存在或已删除（404）。</summary>
        public const string NotFound = "Mes:ProductionLine:NotFound";
    }

    /// <summary>工艺路线相关错误码（M1 基础数据管理）。</summary>
    public static class ProcessRoute
    {
        /// <summary>工艺路线必须绑定产品物料（400）。</summary>
        public const string ProductMaterialRequired = "Mes:ProcessRoute:ProductMaterialRequired";

        /// <summary>工艺路线绑定的产品物料不存在或已删除（400）。</summary>
        public const string ProductMaterialNotFound = "Mes:ProcessRoute:ProductMaterialNotFound";

        /// <summary>工艺路线名称在租户内已存在（409）。</summary>
        public const string NameDuplicated = "Mes:ProcessRoute:NameDuplicated";

        /// <summary>工艺路线不存在或已删除（404）。</summary>
        public const string NotFound = "Mes:ProcessRoute:NotFound";

        /// <summary>工艺路线名称不能为空（400）。</summary>
        public const string NameRequired = "Mes:ProcessRoute:NameRequired";
    }

    /// <summary>工序相关错误码（M1 基础数据管理）。</summary>
    public static class ProcessStep
    {
        /// <summary>工序序号在路线内已存在（400）。</summary>
        public const string SequenceDuplicated = "Mes:ProcessStep:SequenceDuplicated";

        /// <summary>工序序号必须为正整数（400）。</summary>
        public const string SequenceInvalid = "Mes:ProcessStep:SequenceInvalid";

        /// <summary>工序名称不能为空（400）。</summary>
        public const string StepNameRequired = "Mes:ProcessStep:StepNameRequired";

        /// <summary>标准工时不允许为负数（400）。</summary>
        public const string StandardHoursNegative = "Mes:ProcessStep:StandardHoursNegative";

        /// <summary>工序不存在或已删除（404）。</summary>
        public const string NotFound = "Mes:ProcessStep:NotFound";
    }

    /// <summary>BOM 相关错误码（M1-S2 落地环形引用规则，M2 BOM 管理补齐其余场景）。</summary>
    public static class Bom
    {
        /// <summary>BOM 层级出现自引用或环形引用，如 A→B→A（400）。</summary>
        public const string CircularReference = "Mes:Bom:CircularReference";

        /// <summary>明细子件指向产品自身（400，等价于环路长度 1）。</summary>
        public const string SelfReference = "Mes:Bom:SelfReference";

        /// <summary>BOM 头不存在或已删除（404）。</summary>
        public const string NotFound = "Mes:Bom:NotFound";

        /// <summary>BOM 明细行不存在或已删除（404）。</summary>
        public const string LineNotFound = "Mes:Bom:LineNotFound";

        /// <summary>父件（产品）物料不能为空（400）。</summary>
        public const string ProductMaterialRequired = "Mes:Bom:ProductMaterialRequired";

        /// <summary>父件（产品）物料不存在或已删除（400）。</summary>
        public const string ProductMaterialNotFound = "Mes:Bom:ProductMaterialNotFound";

        /// <summary>子件物料不能为空（400）。</summary>
        public const string ChildMaterialRequired = "Mes:Bom:ChildMaterialRequired";

        /// <summary>子件物料不存在或已删除（400）。</summary>
        public const string ChildMaterialNotFound = "Mes:Bom:ChildMaterialNotFound";

        /// <summary>版本号不能为空（400）。</summary>
        public const string VersionRequired = "Mes:Bom:VersionRequired";

        /// <summary>版本号长度超出上限（400）。</summary>
        public const string VersionTooLong = "Mes:Bom:VersionTooLong";

        /// <summary>同一租户、同一产品下版本号已存在（409）。</summary>
        public const string VersionDuplicated = "Mes:Bom:VersionDuplicated";

        /// <summary>同一产品已存在生效版本，不能再次审批通过（409，D-M2-3）。</summary>
        public const string ApprovedVersionConflict = "Mes:Bom:ApprovedVersionConflict";

        /// <summary>当前状态不允许该操作（409）。</summary>
        public const string InvalidStatusTransition = "Mes:Bom:InvalidStatusTransition";

        /// <summary>非 Draft 状态不允许修改明细（409）。</summary>
        public const string NotEditable = "Mes:Bom:NotEditable";

        /// <summary>提交审批前至少需要一条明细（400）。</summary>
        public const string LinesRequired = "Mes:Bom:LinesRequired";

        /// <summary>单位用量必须大于 0（400）。</summary>
        public const string QuantityInvalid = "Mes:Bom:QuantityInvalid";

        /// <summary>损耗率必须在 0 到 1 之间（400）。</summary>
        public const string LossRateInvalid = "Mes:Bom:LossRateInvalid";

        /// <summary>层级必须为正整数（400）。</summary>
        public const string BomLevelInvalid = "Mes:Bom:BomLevelInvalid";

        /// <summary>产品没有已生效的 BOM 版本（400，D-M2-6）。</summary>
        public const string NoActiveVersion = "Mes:Bom:NoActiveVersion";

        /// <summary>展开深度超出允许范围（400，默认 10，硬上限 20）。</summary>
        public const string MaxLevelInvalid = "Mes:Bom:MaxLevelInvalid";
    }

    /// <summary>生产工单相关错误码（M3 生产工单管理）。</summary>
    public static class WorkOrder
    {
        /// <summary>工单不存在或已删除（404）。</summary>
        public const string NotFound = "Mes:WorkOrder:NotFound";

        /// <summary>工单号不能为空（400）。</summary>
        public const string OrderNoRequired = "Mes:WorkOrder:OrderNoRequired";

        /// <summary>工单号长度超出上限（400）。</summary>
        public const string OrderNoTooLong = "Mes:WorkOrder:OrderNoTooLong";

        /// <summary>工单号在租户内已存在（409）。</summary>
        public const string OrderNoDuplicated = "Mes:WorkOrder:OrderNoDuplicated";

        /// <summary>工单号一经生成即永久不可变，创建后再改号被拒（409，A3 / T-DOC-04）。</summary>
        public const string OrderNoImmutable = "Mes:WorkOrder:OrderNoImmutable";

        /// <summary>工单必须绑定产品物料（400）。</summary>
        public const string ProductMaterialRequired = "Mes:WorkOrder:ProductMaterialRequired";

        /// <summary>计划产量必须大于 0（400，D-M3 冻结）。</summary>
        public const string InvalidPlannedQty = "Mes:WorkOrder:InvalidPlannedQty";

        /// <summary>计划结束日期不得早于计划开始日期（400）。</summary>
        public const string InvalidPlannedDateRange = "Mes:WorkOrder:InvalidPlannedDateRange";

        /// <summary>报工数量非法：合格/不良/报废为负，或报废数超出不良数（400，D-M3-6）。</summary>
        public const string InvalidReportQty = "Mes:WorkOrder:InvalidReportQty";

        /// <summary>领料明细指定的物料不存在或已删除（400）。</summary>
        public const string MaterialNotFound = "Mes:WorkOrder:MaterialNotFound";

        /// <summary>领料明细行不存在或已删除（404）。</summary>
        public const string MaterialLineNotFound = "Mes:WorkOrder:MaterialLineNotFound";

        /// <summary>同一工单同一物料重复展开为多行领料明细（409）。</summary>
        public const string MaterialDuplicated = "Mes:WorkOrder:MaterialDuplicated";

        /// <summary>领料数量非法：必须大于 0 且不得超过剩余应领数量（400）。</summary>
        public const string IssueQtyInvalid = "Mes:WorkOrder:IssueQtyInvalid";

        /// <summary>D19：领料确认请求未提供任何明细行（400）。</summary>
        public const string IssueItemsRequired = "Mes:WorkOrder:IssueItemsRequired";

        /// <summary>当前状态不允许该操作（409）。</summary>
        public const string InvalidStateTransition = "Mes:WorkOrder:InvalidStateTransition";

        /// <summary>完工前仍有工序未报工（400）。</summary>
        public const string StepNotReported = "Mes:WorkOrder:StepNotReported";

        /// <summary>完工前实际产出未达到计划产量阈值（400）。</summary>
        public const string OutputBelowThreshold = "Mes:WorkOrder:OutputBelowThreshold";

        /// <summary>下达/领料前存在未领料明细（400）。</summary>
        public const string MaterialNotIssued = "Mes:WorkOrder:MaterialNotIssued";

        /// <summary>工单锁定的 BOM 版本已不是生效版本（409，D-M3-3）。</summary>
        public const string BomVersionObsolete = "Mes:WorkOrder:BomVersionObsolete";
    }

    /// <summary>单据序列相关错误码（M3 单号生成）。</summary>
    public static class Document
    {
        /// <summary>单据类型不能为空（400）。</summary>
        public const string DocTypeRequired = "Mes:Document:DocTypeRequired";

        /// <summary>单据序列号生成失败，请重试（500，D-M3-7 原子自增）。</summary>
        public const string NumberGenerationFailed = "Mes:Document:NumberGenerationFailed";
    }

    /// <summary>库存相关错误码（M4 库存管理，《M4-S0-上下文装载与任务拆解.md》§3.4）。</summary>
    public static class Inventory
    {
        /// <summary>可用量不足，领料扣减被拒绝（409，T-INV-02）。不落任何流水。</summary>
        public const string InsufficientStock = "Mes:Inventory:InsufficientStock";

        /// <summary>扣减过程中台账行版本漂移（409，D-M4-3，由 AbpDbConcurrencyException 转换而来）。</summary>
        public const string ConcurrencyConflict = "Mes:Inventory:ConcurrencyConflict";

        /// <summary>扣减后库存将小于 0，领域层硬约束拒绝（409，T-INV-08）。</summary>
        public const string NegativeOnHand = "Mes:Inventory:NegativeOnHand";

        /// <summary>库存数量非法：非正数或精度越界（400）。</summary>
        public const string InvalidQty = "Mes:Inventory:InvalidQty";

        /// <summary>盘点实盘数量非法：为负或格式不正确（400）。</summary>
        public const string InvalidAdjustQty = "Mes:Inventory:InvalidAdjustQty";

        /// <summary>盘点无差额，返回当前快照并附提示，不视为错误（T-INV-06）。</summary>
        public const string AdjustNoDifference = "Mes:Inventory:AdjustNoDifference";

        /// <summary>红冲不被允许：单据非 Completed、被冲销流水本身是 Reversal，或已红冲过（409，D-M4-4）。</summary>
        public const string ReversalNotAllowed = "Mes:Inventory:ReversalNotAllowed";

        /// <summary>被冲销的原流水不存在或已删除（400，D-M4-4）。</summary>
        public const string OriginalTransactionMissing = "Mes:Inventory:OriginalTransactionMissing";

        /// <summary>物料 + 仓库无台账行（404），仅用于必须有既有库存的出库场景。</summary>
        public const string LedgerNotFound = "Mes:Inventory:LedgerNotFound";
    }

    /// <summary>通用查询参数错误码（列表查询 Sorting / 分页口径，API规范.md §4.2）。</summary>
    public static class Querying
    {
        /// <summary>排序字段不在白名单内（400）。</summary>
        public const string InvalidSorting = "Mes:Querying:InvalidSorting";
    }
}
