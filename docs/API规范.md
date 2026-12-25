# MES 系统 API 规范

版本：v3.2｜日期：2026-12-26｜技术栈：.NET 10 LTS + ABP.IO Framework 10.x + Angular 20 + PostgreSQL 15+

> v3.1（2026-12-25，M4-S6 实测回填）：§8.4 端点表补齐 `POST /api/app/stock-transactions/reversal` 与 `GET /api/app/warehouse-locations` 两行；新增 §8.4.2 红字反向端点契约、§8.4.3 运行时实测确认（鉴权矩阵 403/401 与状态码实测）；契约测试用例数修正为 10 项。
> v3.2（2026-12-26，M4-S7 模块验收回填）：§8.4 表格修正 `POST /api/app/stock-transactions/adjust` 的流水产出说明（原写「生成 `Adjustment` 流水」不成立）；新增 §8.4.4 冻结 D-M4-21（流水三类口径）与 D-M4-22（关联单号跳转口径），并补 Swagger 模块分组归属说明。

> 本文档是《需求文档.md》v3.0 的配套契约说明，对应需求文档 §2（业务模块范围）、§5（数据模型要点）、§8.1（API 契约规范）、§11（技术亮点）。接口清单只覆盖四个模块的主干能力，不含报表、财务与第三方集成。

---

## 1. 基础约定

### 1.1 基础路径

统一使用 `/api/{module}/{entity}` 两级前缀，module 与需求文档 §2 的模块编号一一对应：

| 模块 | module 段 | 覆盖范围 | 需求文档章节 |
|---|---|---|---|
| M1 基础数据 | `app` | 物料、工艺路线、工序、车间、产线 | §3 M1 |
| M2 BOM | `bom` | BOM 主数据、BOM 明细、展开计算 | §3 M2 |
| M3 生产工单 | `workorder` | 工单、领料、报工、完工入库 | §3 M3 |
| M4 库存 | `app` | 库存台账、出入库流水、入库/出库记录、盘点调整、库位（D-M4-1 裁定：沿用 `/api/app`） | §3 M4 |

- 实体段使用**复数小写连字符**形式：`materials`、`bom-headers`、`work-orders`、`stock-transactions`。
- 业务动作以「实体 ID + 动词」作为子资源路径，例如 `/api/app/work-orders/{id}/release`，不使用 `?action=xxx` 这类查询参数承载写操作。
- 不在 URL 中携带 API 版本号，版本通过 Swagger 文档分组区分，详见 §7。

### 1.2 请求与响应格式

| 项目 | 约定 |
|---|---|
| Content-Type | `application/json; charset=utf-8`（`GET` 之外的方法必须显式声明） |
| 主键类型 | `Guid` 字符串（小写带连字符），对应需求文档 §5「所有实体继承 Entity<Guid>」 |
| 时间格式 | ISO 8601，统一 UTC，如 `2026-12-13T08:30:00Z`；前端按浏览器时区展示 |
| 数量与金额 | `decimal`，保留 4 位小数，序列化为 JSON 数值类型 |
| 枚举 | 序列化为**字符串**（如 `"RawMaterial"` 而非 `0`），由宿主 `Mes.HttpApi.Host` 的 MVC `JsonOptions.JsonSerializerOptions` 中的 `MesStringEnumConverter` 统一配置（`System.Text.Json` 枚举字符串序列化的严格实现，见 §8.1.5-D16）；请求侧同时接受枚举名与**已定义的**整数序号 |
| 空值 | 未赋值的可选字段返回 `null`，不省略字段名 |

---

## 2. 统一响应包装

### 2.1 包装结构

所有接口返回统一包装体：

```json
{
  "success": true,
  "data": { },
  "errors": []
}
```

| 字段 | 类型 | 说明 |
|---|---|---|
| `success` | boolean | 业务是否成功；HTTP 4xx/5xx 时固定为 `false` |
| `data` | object / array / null | 成功时为业务数据，失败时为 `null` |
| `errors` | array | 失败时为错误对象数组，成功时为空数组 |

ABP 框架默认直接返回 DTO 实体、错误走 `RemoteServiceErrorResponse`。本项目在 `Mes.HttpApi.Host` 层注册一个全局 `IAsyncResultFilter`，把两类返回统一收敛为上述包装体，前端只需处理一种结构。

### 2.2 分页响应结构

列表接口的 `data` 部分固定为：

```json
{
  "success": true,
  "data": {
    "page": 1,
    "pageSize": 10,
    "totalCount": 37,
    "items": []
  },
  "errors": []
}
```

| 字段 | 说明 |
|---|---|
| `page` | 当前页码，**从 1 开始**，由请求参数换算得出 |
| `pageSize` | 每页条数，等于请求的 `MaxResultCount` |
| `totalCount` | 满足筛选条件的总记录数（不受分页影响） |
| `items` | 当前页数据数组 |

> 换算关系：`page = SkipCount / MaxResultCount + 1`。前端分页组件只认 `page/pageSize`，后端接收 ABP 原生的 `SkipCount/MaxResultCount`，两者的换算在包装过滤器里完成，业务代码不感知。

---

## 3. REST 路由风格

### 3.1 CRUD 标准映射

| 操作 | 方法 | 路径 | 成功状态码 |
|---|---|---|---|
| 列表查询 | `GET` | `/api/{module}/{entities}` | 200 |
| 单条详情 | `GET` | `/api/{module}/{entities}/{id}` | 200 |
| 新增 | `POST` | `/api/{module}/{entities}` | 201 |
| 全量更新 | `PUT` | `/api/{module}/{entities}/{id}` | 200 |
| 删除 | `DELETE` | `/api/{module}/{entities}/{id}` | 204 |

### 3.2 业务动作动词

非 CRUD 的状态变更与计算类操作，统一以动词子路径表达，全部使用 `POST`：

| 动词 | 语义 | 适用 |
|---|---|---|
| `submit` | 提交审批 | BOM 头、需审批单据 |
| `approve` / `reject` | 审批通过 / 驳回 | BOM 头 |
| `expand` | 多级展开计算 | BOM |
| `release` | 下达工单 | 生产工单 |
| `issue` | 领料发料确认 | 生产工单 |
| `report` | 报工 | 生产工单 |
| `complete` | 完工入库 | 生产工单 |
| `close` | 关闭归档 | 生产工单 |
| `cancel` | 作废 | 生产工单、单据 |
| `adjust` | 盘点调整 | 库存 |

约束：动词路径只做「发起一个明确业务动作」，不接受整体实体覆盖式更新；需要更新字段请走 `PUT`。

---

## 4. 列表查询参数

### 4.1 通用参数

| 参数 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `Filter` | string | 空 | 对主字段（编码 + 名称）做**包含**匹配，大小写不敏感，服务端拼接 `ILIKE '%' \|\| @Filter \|\| '%'` |
| `Sorting` | string | 空（按 `CreationTime desc`） | 排序表达式，见 §4.2 |
| `SkipCount` | int | 0 | 跳过条数，`>= 0` |
| `MaxResultCount` | int | 10 | 每页条数，范围 `1–100`，超出按 100 截断 |

`Filter` 是单一模糊入口，不承载字段级精确过滤。字段级筛选以显式查询参数传入，例如 `status`、`materialId`、`warehouseId`、`lineId`。

### 4.2 Sorting 规则

- 单字段：`code asc`、`creationTime desc`
- 多字段：`status asc, code desc`（逗号分隔，优先级从左到右）
- 方向缺省为 `asc`
- **字段名白名单校验**：只接受实体对外暴露的排序字段，非法字段返回 `400`，避免任意列排序被打穿为查询引擎

### 4.3 示例

```
GET /api/app/materials?Filter=铝&Sorting=code%20asc&SkipCount=0&MaxResultCount=10
```

对应 SQL 语义：`WHERE (code ILIKE '%铝%' OR name ILIKE '%铝%') ORDER BY code ASC LIMIT 10 OFFSET 0`

---

## 5. 错误响应与业务错误码

### 5.1 错误结构

```json
{
  "success": false,
  "data": null,
  "errors": [
    {
      "code": "Mes:Inventory:InsufficientStock",
      "message": "物料 铝合金板材 库存不足，当前可用 12.0000，本次需求 20.0000。",
      "details": null
    }
  ]
}
```

| 字段 | 说明 |
|---|---|
| `code` | 机器可读错误码，命名规则见 §5.3；前端按此做分支处理与多语言映射 |
| `message` | 中文可读提示，**可直接展示给用户**，不暴露堆栈与 SQL |
| `details` | 字段级校验明细（键值对）或补充信息，无则为 `null` |

### 5.2 HTTP 状态码映射

| 状态码 | 场景 |
|---|---|
| 400 | 参数校验失败、业务前置条件不满足（如 BOM 环形引用） |
| 401 | 未携带 Token 或 Token 过期 |
| 403 | 已认证但缺少权限点 |
| 404 | 资源不存在或已删除 |
| 409 | 状态冲突（非法状态流转）、并发冲突、库存不足 |
| 500 | 未预期异常，仅返回通用提示，细节写 Serilog |

> **401 实现说明（M1-S4 修正，2026-12-15）**：本表原已定义「未携带 Token → 401」，但 ABP 默认的 Cookie 认证方案会把未认证的 API 请求 `302` 重定向到 `/Account/Login`，与本文档不一致。S4 已在 API 宿主层修正（`MesHttpApiHostModule.ConfigureApiFriendlyCookieRedirects`）：`/api` 前缀路径的 `OnRedirectToLogin` 直接返回 `401`、`OnRedirectToAccessDenied` 返回 `403`，非 `/api` 路径（账户页、Swagger UI）保持原有重定向与页面行为。实测：未认证裸访问 `GET /api/app/materials` → `401`，无效 Bearer → `401`，有效令牌 → `200`，`/swagger/index.html` 与 `/Account/Login` 均 `200`。

### 5.3 错误码命名规则

格式：`Mes:{模块}:{场景}`，PascalCase，模块取 `Material` / `Warehouse` / `Bom` / `WorkOrder` / `Inventory` / `Document`。

业务异常统一继承 ABP 的 `BusinessException`（基类为 `AbpException`），构造时传入 `code` 与本地化 Key；本地化资源放在 `Mes.Domain.Shared/Localization/Mes/zh-Hans.json`，同一个 Key 同时供给 API 与前端提示。

| 错误码 | HTTP | 触发场景 |
|---|---|---|
| `Mes:Material:CodeDuplicated` | 409 | 物料编码重复 |
| `Mes:Material:InUse` | 409 | 物料已被 BOM 或工单引用，禁止删除 |
| `Mes:Warehouse:CodeDuplicated` | 409 | 仓库编码重复 |
| `Mes:Warehouse:InUse` | 409 | 仓库被物料的默认仓库、下级仓库、库存流水或台账引用，禁止删除 |
| `Mes:Bom:CircularReference` | 400 | BOM 展开时检测到环形引用（如 A→B→A） |
| `Mes:Bom:NoActiveVersion` | 400 | 产品无生效版本 BOM，无法创建工单 |
| `Mes:Bom:InvalidStatusTransition` | 409 | BOM 头状态流转非法 |
| `Mes:WorkOrder:InvalidStateTransition` | 409 | 工单状态流转非法（如 Created 直接跳 Completed） |
| `Mes:WorkOrder:MaterialNotIssued` | 400 | 领料未核销，不允许完工 |
| `Mes:WorkOrder:OutputBelowThreshold` | 400 | 实际产量低于计划产量 95%，不允许完工 |
| `Mes:WorkOrder:StepNotReported` | 400 | 存在未报工的工序 |
| `Mes:Inventory:InsufficientStock` | 409 | 库存不足以支撑本次领料 |
| `Mes:Inventory:ConcurrencyConflict` | 409 | 乐观锁版本号不一致，库存被并发修改 |
| `Mes:Inventory:NegativeOnHand` | 409 | 台账扣减后为负（领域不变量兜底，应用层应已被 `InsufficientStock` 拦截） |
| `Mes:Inventory:InvalidQty` | 400 | 数量非法：非正数或小数位超过 4 位 |
| `Mes:Inventory:InvalidAdjustQty` | 400 | 盘点实盘数量非法（负数） |
| `Mes:Inventory:AdjustNoDifference` | 200（不抛异常） | 盘点差额为 0，无流水生成；仅作提示 Key，随 `data.message` 返回，不映射错误状态码（D-M4-18） |
| `Mes:Inventory:ReversalNotAllowed` | 409 | 红冲被拒：来源单据未 `Completed` 或该流水已红冲 |
| `Mes:Inventory:OriginalTransactionMissing` | 404 | 红冲引用的原流水不存在 |
| `Mes:Inventory:LedgerNotFound` | 404 | 物料在目标仓库无台账，无法出库/调整 |
| `Mes:Document:NumberGenerationFailed` | 500 | 单据号流水生成失败 |

---

## 6. 鉴权方式

### 6.1 获取 Token

认证由 OpenIddict + ASP.NET Core Identity 提供（需求文档 §1）。采用密码模式获取 JWT：

```
POST /connect/token
Content-Type: application/x-www-form-urlencoded

grant_type=password&client_id=Mes_App&username=admin&password=***&scope=Mes
```

响应：

```json
{
  "access_token": "eyJhbGciOi...",
  "expires_in": 3600,
  "token_type": "Bearer",
  "refresh_token": "eyJhbGciOi..."
}
```

- 访问令牌有效期 1 小时；过期后用 `grant_type=refresh_token&refresh_token=xxx` 换取新令牌。
- 初始管理员账号由 `Mes.DbMigrator` 种子数据创建，密码取自环境变量 `Mes__Seed__AdminPassword`（需求文档 §6.4），不写入代码与文档。

### 6.2 携带方式

除 `/connect/token` 外的所有接口必须携带：

```
Authorization: Bearer <access_token>
```

### 6.3 权限点

权限点通过 `PermissionDefinition` 在代码中定义（不入库，需求文档 §5），命名格式 `Mes.{资源}.{动作}`。权限点共 21 个，其中 M1 基础数据 12 个（物料 4 个、仓库 2 个、工艺路线 2 个、车间 2 个、产线 2 个），M2 2 个（`Mes.Boms` / `Mes.Boms.Manage`），M3 3 个（`Mes.WorkOrders` / `Mes.WorkOrders.Manage` / `Mes.Production.Execute`），M4 2 个（`Mes.Inventories` / `Mes.Inventories.Adjust`，D-M4-6 口径）：

| 权限点 | 说明 |
|---|---|
| `Mes.Materials` | 物料查询 |
| `Mes.Materials.Create` / `.Update` / `.Delete` | 物料维护 |
| `Mes.Warehouses` | 仓库查询（列表、详情、下拉选项） |
| `Mes.Warehouses.Manage` | 仓库新增、修改、删除 |
| `Mes.ProcessRoutes` | 工艺路线查询（含路线下工序） |
| `Mes.ProcessRoutes.Manage` | 工艺路线新增、修改、删除、追加工序 |
| `Mes.Workshops` | 车间查询 |
| `Mes.Workshops.Manage` | 车间新增、修改、删除 |
| `Mes.ProductionLines` | 产线查询 |
| `Mes.ProductionLines.Manage` | 产线新增、修改、删除 |
| `Mes.Boms` / `Mes.Boms.Manage` | BOM 查询 / 维护与审批 |
| `Mes.WorkOrders` | 工单查询 |
| `Mes.WorkOrders.Manage` | 工单创建、下达、报工 |
| `Mes.Production.Execute` | 领料、完工入库执行 |
| `Mes.Inventories` | 库存查询 |
| `Mes.Inventories.Adjust` | 盘点调整 |

应用服务方法上以 `[Authorize(MesPermissions.WorkOrders.Manage)]` 声明。未认证返回 `401`，无权限返回 `403`。

### 6.4 AntiForgery 约束

ABP 对非 `GET` 请求启用 AntiForgery 校验，生产环境前后端同源部署（由 `Mes.HttpApi.Host` 托管 Angular 构建产物）时由框架自动下发并校验 Token。

开发环境下 Angular 走 `localhost:4200`、后端走 `localhost:5000`，属跨源写操作，缺少 Token 会直接返回 `400`。两种处理方式（需求文档 §4.2.1）：

1. **推荐**：在 Angular `proxy.conf.json` 中把 `/api` 与 `/connect` 代理到后端端口，使请求变为同源。
2. 后端显式配置 CORS 并在请求头手动携带 `RequestVerificationToken`。

---

## 7. Swagger 约定

- 仅开发环境开启：`/swagger`。生产环境通过配置项 `Swagger:Enabled=false` 关闭，避免接口清单外泄。
- **按模块分组**，四个文档：`m1-basic`、`m2-bom`、`m3-workorder`、`m4-inventory`。分组依据是控制器上的 `[ApiExplorerSettings(GroupName = "m3-workorder")]`，与 §1.1 的 module 段保持一一对应。
- 项目开启 `GenerateDocumentationFile`，**每个公开接口必须有 XML 注释**：`<summary>` 必写，含业务前置条件；`<param>` 说明参数约束；`<response code="400/409">` 标注可能返回的业务错误码。
- Bearer 安全定义已在 Swagger 中注册，点击右上角 `Authorize` 填入 `access_token` 即可调试全部受保护接口。
- 枚举在 Swagger 中展示为字符串枚举值，与 §1.2 的序列化约定一致。
- **前端 libs 前置**：本仓库前端为 Angular，MVC UI 只承载 Swagger UI 与账户页面，两者的样式与脚本均来自 `wwwroot/libs`。该目录由 `abp install-libs` 生成、被 `.gitignore` 排除**不入库**，首次 clone 后必须在 `src/Mes.HttpApi.Host` 目录执行一次。未安装时 ABP 的 libs 校验不通过：Swagger UI 与 `swagger.json` 返回 `500`（`The Libs folder is missing!`），账户页面报 `Could not find the bundle file '/libs/abp/core/abp.css' for the bundle 'LeptonXLite.Global'!`。宿主曾用 `AbpMvcLibsOptions.CheckLibs = false` 在开发环境跳过该校验，**该开关已移除**，缺 libs 会直接表现为请求失败而非静默降级；纯 REST 接口不依赖 libs。生产环境 `Swagger:Enabled=false`，行为不变。安装步骤与报错对照见《环境搭建.md》§6.2。

XML 注释示例：

```csharp
/// <summary>
/// 下达生产工单。仅 Created 状态可下达，下达后进入 Released，并锁定 BOM 版本。
/// </summary>
/// <param name="id">工单 ID</param>
/// <response code="200">下达成功，返回更新后的工单</response>
/// <response code="409">当前状态不允许下达，错误码 Mes:WorkOrder:InvalidStateTransition</response>
```

---

## 8. 各模块接口清单与示例

以下按模块列接口清单：§8.1 为 M1 的可冻结完整契约表（含路径、权限点、参数、字段、状态码与错误码），§8.2 起仍只列主干接口。请求体省略审计字段（`creationTime`、`creatorId` 等由框架自动填充，不接收客户端传入）。

### 8.1 M1 基础数据 `/api/app`

M1 共 **27 个端点**：由 `Mes.Application` 下 5 个约定式控制器（URL 段经 `MesUrlControllerNameNormalizer` 复数化）+ 1 个显式控制器（`ProcessRouteStepsController`）暴露，Swagger 文档分组 `m1-basic`、路由前缀 `api/app`。

| 资源 | 端点段 | 端点数 |
|---|---|---|
| 物料 | `/api/app/materials` | 5 |
| 仓库 | `/api/app/warehouses` | 5 |
| 车间 | `/api/app/workshops` | 5 |
| 产线 | `/api/app/production-lines` | 5 |
| 工艺路线 | `/api/app/process-routes` | 5 |
| 工艺路线工序（动词子路径） | `/api/app/process-routes/{id}/steps` | 2 |
| **合计** | | **27** |

> D13/D3 裁定（见 §8.1.5）：工序为工艺路线聚合内的子实体，读写入口统一收敛到 `/api/app/process-routes/{id}/steps`，原「工序独立资源」`/api/app/process-steps` 的 5 个端点（原 #28–#32）已删除，因此总数由 32 降为 27。工序数据只能经工艺路线聚合操作，不再有独立资源路径。
> 文档原列的 16 个主端点（物料 5、仓库 5、工艺路线 4、车间 1、产线 1）已全部保留在下表；其余端点为 S3 接口层已实现、原文档未列的单条详情与写操作端点，本次按实际代码补齐。
> 请求体不含审计字段（`creationTime`、`creatorId`、`lastModificationTime` 等由框架填充，客户端传入无效）；枚举字段一律传枚举名（`category` 取 `RawMaterial` / `SemiFinished` / `FinishedGood`，与《数据库设计.md》§3.4 的 `MaterialCategory` 一致），响应同样返回枚举名。D16 裁定后，请求侧同时接受**已定义**的整数序号（`0`/`1`/`2`）以兼容旧调用方，未定义序号（如 `99`）与未知枚举名返回 `400`（见 §8.1.5-D16）。

#### 8.1.1 完整接口契约表

说明：`Filter` 统一走 §4.1 的包含匹配（大小写不敏感）；`Sorting` 的白名单随资源固定，见各行「路径/查询参数」列；缺少 `Authorization: Bearer` 返回 `401`，缺少该行权限点返回 `403`（见 §5.2、§6.3）。

> **S4 实测对齐（2026-12-15）**：
> 1. `m1-basic` 分组 Swagger JSON 实测 **27 个操作**（11 条路径），与下表 27 行逐条一一对应，无缺失、无多余。
> 2. 六个创建端点（#3、#8、#13、#18、#23、#27）已在 Swagger 中声明 `201` 产出（`[ProducesResponseType(…, StatusCodes.Status201Created)]`），实测调用同样返回 `201`，声明与行为一致；实现未改动返回逻辑。
> 3. 未认证响应按 §5.2 的 401 说明修正后实测一致：裸访问 → `401`、无效 Bearer → `401`、有效令牌 → `200`/`201`/`204`。

| # | 方法 | 完整路径 | 所需权限点 | 路径 / 查询参数 | 请求体字段 | 成功响应 data | 状态码 | 可能触发的业务错误码 |
|---|---|---|---|---|---|---|---|---|
| 1 | `GET` | `/api/app/materials` | `Mes.Materials` | `Filter`: string 可选（空）；`category`: enum? 可选；`isActive`: bool? 可选；`Sorting`: string 可选（缺省按 `creationTime` 降序，白名单 `code`/`name`/`spec`/`unit`/`category`/`safetyStockQty`/`isActive`/`creationTime`）；`SkipCount`: int 可选（默认 0）；`MaxResultCount`: int 可选（默认 10，上限 100） | 无 | 分页对象，`items` 为 `MaterialDto[]` | 200 | 非法 `Sorting` 字段 → 400（`AbpValidationException`，见 §8.1.5-D9） |
| 2 | `GET` | `/api/app/materials/{id}` | `Mes.Materials` | `id`: guid 必填（路径） | 无 | `MaterialDto` | 200 | 资源不存在 → 404（框架 `EntityNotFoundException`，见 §8.1.5-D5） |
| 3 | `POST` | `/api/app/materials` | `Mes.Materials.Create` | 无 | `code`: string 必填，≤32；`name`: string 必填，≤128；`spec`: string? 可选，≤256；`unit`: string 必填，≤16；`category`: enum? 可选（`RawMaterial`/`SemiFinished`/`FinishedGood`，D16 后兼容已定义序号 `0`/`1`/`2`，未定义值 → 400）；`defaultWarehouseId`: guid? 可选；`safetyStockQty`: decimal 可选（默认 0，≥0，精度 18,4）；`isActive`: bool 可选（默认 `true`） | `MaterialDto` | 201 | `Mes:Material:CodeRequired`(400)、`CodeTooLong`(400)、`NameRequired`(400)、`SpecTooLong`(400)、`UnitRequired`(400)、`SafetyStockNegative`(400)、`DefaultWarehouseNotFound`(400)、`CodeDuplicated`(409) |
| 4 | `PUT` | `/api/app/materials/{id}` | `Mes.Materials.Update` | `id`: guid 必填（路径） | 同 #3（全量覆盖，字段必填性一致） | `MaterialDto` | 200 | 同 #3；另资源不存在 → 404 |
| 5 | `DELETE` | `/api/app/materials/{id}` | `Mes.Materials.Delete` | `id`: guid 必填（路径） | 无 | 无（`data` 为 `null`） | 204 | `Mes:Material:InUse`(409，当前只校验被工艺路线 `productMaterialId` 引用；BOM(M2)/工单(M3) 引用校验待补，见 §8.1.5-D8)；资源不存在 → 404 |
| 6 | `GET` | `/api/app/warehouses` | `Mes.Warehouses` | `Filter`: string 可选（匹配 `code`+`name`）；`parentId`: guid? 可选；`isActive`: bool? 可选；`Sorting`: string 可选（缺省 `creationTime` 降序，白名单 `code`/`name`/`location`/`isActive`/`creationTime`）；`SkipCount`: int 可选（默认 0）；`MaxResultCount`: int 可选（默认 10，上限 100） | 无 | 分页对象，`items` 为 `WarehouseDto[]` | 200 | 非法 `Sorting` 字段 → 400 |
| 7 | `GET` | `/api/app/warehouses/{id}` | `Mes.Warehouses` | `id`: guid 必填（路径） | 无 | `WarehouseDto` | 200 | 资源不存在 → 404 |
| 8 | `POST` | `/api/app/warehouses` | `Mes.Warehouses.Manage` | 无 | `code`: string 必填，≤32（租户内唯一）；`name`: string 必填，≤64；`parentId`: guid? 可选（上级仓库）；`location`: string? 可选，≤128；`isActive`: bool 可选（默认 `true`） | `WarehouseDto` | 201 | `Mes:Warehouse:CodeRequired`(400)、`NameRequired`(400)、`ParentSelfReference`(400)、`ParentNotFound`(400)、`ParentCircularReference`(400)、`CodeDuplicated`(409) |
| 9 | `PUT` | `/api/app/warehouses/{id}` | `Mes.Warehouses.Manage` | `id`: guid 必填（路径） | 同 #8（全量覆盖） | `WarehouseDto` | 200 | 同 #8；另资源不存在 → 404 |
| 10 | `DELETE` | `/api/app/warehouses/{id}` | `Mes.Warehouses.Manage` | `id`: guid 必填（路径） | 无 | 无（`data` 为 `null`） | 204 | `Mes:Warehouse:InUse`(409，存在下级仓库或被物料 `defaultWarehouseId` 引用)；资源不存在 → 404 |
| 11 | `GET` | `/api/app/workshops` | `Mes.Workshops` | `Filter`: string 可选（仅匹配 `name`）；`Sorting`: string 可选（缺省按 `name` 升序，白名单 `name`/`location`/`creationTime`）；`SkipCount`: int 可选（默认 0）；`MaxResultCount`: int 可选（默认 10，上限 100） | 无 | 分页对象，`items` 为 `WorkshopDto[]` | 200 | 非法 `Sorting` 字段 → 400 |
| 12 | `GET` | `/api/app/workshops/{id}` | `Mes.Workshops` | `id`: guid 必填（路径） | 无 | `WorkshopDto` | 200 | 资源不存在 → 404 |
| 13 | `POST` | `/api/app/workshops` | `Mes.Workshops.Manage` | 无 | `name`: string 必填，≤64（租户内唯一）；`location`: string? 可选，≤128 | `WorkshopDto` | 201 | `Mes:Workshop:NameRequired`(400)、`NameDuplicated`(409) |
| 14 | `PUT` | `/api/app/workshops/{id}` | `Mes.Workshops.Manage` | `id`: guid 必填（路径） | 同 #13（全量覆盖） | `WorkshopDto` | 200 | 同 #13；另资源不存在 → 404 |
| 15 | `DELETE` | `/api/app/workshops/{id}` | `Mes.Workshops.Manage` | `id`: guid 必填（路径） | 无 | 无（`data` 为 `null`） | 204 | `Mes:Workshop:InUse`(409，车间下存在产线)；资源不存在 → 404 |
| 16 | `GET` | `/api/app/production-lines` | `Mes.ProductionLines` | `Filter`: string 可选（仅匹配 `name`）；`workshopId`: guid? 可选；`Sorting`: string 可选（缺省按 `name` 升序，白名单 `name`/`workshopId`/`creationTime`）；`SkipCount`: int 可选（默认 0）；`MaxResultCount`: int 可选（默认 10，上限 100） | 无 | 分页对象，`items` 为 `ProductionLineDto[]` | 200 | 非法 `Sorting` 字段 → 400 |
| 17 | `GET` | `/api/app/production-lines/{id}` | `Mes.ProductionLines` | `id`: guid 必填（路径） | 无 | `ProductionLineDto` | 200 | 资源不存在 → 404 |
| 18 | `POST` | `/api/app/production-lines` | `Mes.ProductionLines.Manage` | 无 | `name`: string 必填，≤64（同一车间内唯一）；`workshopId`: guid 必填 | `ProductionLineDto` | 201 | `Mes:ProductionLine:WorkshopRequired`(400)、`WorkshopNotFound`(400)、`NameRequired`(400)、`NameDuplicated`(409) |
| 19 | `PUT` | `/api/app/production-lines/{id}` | `Mes.ProductionLines.Manage` | `id`: guid 必填（路径） | 同 #18（全量覆盖） | `ProductionLineDto` | 200 | 同 #18；另资源不存在 → 404 |
| 20 | `DELETE` | `/api/app/production-lines/{id}` | `Mes.ProductionLines.Manage` | `id`: guid 必填（路径） | 无 | 无（`data` 为 `null`） | 204 | 资源不存在 → 404（删除前经 `ProductionLineManager.EnsureCanBeDeletedAsync` 校验；M1 阶段该方法无可校验引用，工单/报工引用校验待 M3 落地后补，见 §8.1.5-D11） |
| 21 | `GET` | `/api/app/process-routes` | `Mes.ProcessRoutes` | `Filter`: string 可选（仅匹配 `name`）；`productMaterialId`: guid? 可选；`Sorting`: string 可选（缺省按 `name` 升序，白名单 `name`/`productMaterialId`/`creationTime`）；`SkipCount`: int 可选（默认 0）；`MaxResultCount`: int 可选（默认 10，上限 100） | 无 | 分页对象，`items` 为 `ProcessRouteDto[]` | 200 | 非法 `Sorting` 字段 → 400 |
| 22 | `GET` | `/api/app/process-routes/{id}` | `Mes.ProcessRoutes` | `id`: guid 必填（路径） | 无 | `ProcessRouteDto` | 200 | 资源不存在 → 404 |
| 23 | `POST` | `/api/app/process-routes` | `Mes.ProcessRoutes.Manage` | 无 | `productMaterialId`: guid 必填（绑定产品物料）；`name`: string 必填，≤64（租户内唯一）；`description`: string? 可选，≤512 | `ProcessRouteDto` | 201 | `Mes:ProcessRoute:ProductMaterialRequired`(400)、`ProductMaterialNotFound`(400)、`NameRequired`(400)、`NameDuplicated`(409) |
| 24 | `PUT` | `/api/app/process-routes/{id}` | `Mes.ProcessRoutes.Manage` | `id`: guid 必填（路径） | 同 #23（全量覆盖） | `ProcessRouteDto` | 200 | 同 #23；另资源不存在 → 404 |
| 25 | `DELETE` | `/api/app/process-routes/{id}` | `Mes.ProcessRoutes.Manage` | `id`: guid 必填（路径） | 无 | 无（`data` 为 `null`） | 204 | 资源不存在 → 404（连带删除路线下全部工序；删除前经 `ProcessRouteManager.EnsureCanBeDeletedAsync` 校验，M1 阶段无可校验引用，工单引用校验待 M3 落地后补，见 §8.1.5-D11） |
| 26 | `GET` | `/api/app/process-routes/{id}/steps` | `Mes.ProcessRoutes` | `id`: guid 必填（路径） | 无 | `ListResultDto`：`items` 为 `ProcessStepDto[]`，按 `sequenceNo` 升序，**不分页** | 200 | 路线不存在 → 404 |
| 27 | `POST` | `/api/app/process-routes/{id}/steps` | `Mes.ProcessRoutes.Manage` | `id`: guid 必填（路径） | `sequenceNo`: int? 可选（**客户端可指定**；未传时由服务端取当前最大序号 +1，空路线从 1 开始；与既有工序序号冲突返回 `Mes:ProcessStep:SequenceDuplicated`，见 §8.1.5-D15）；`stepName`: string 必填，≤64；`standardHours`: decimal? 可选，≥0，精度 10,2 | `ProcessStepDto` | 201 | `Mes:ProcessStep:StepNameRequired`(400)、`SequenceInvalid`(400)、`SequenceDuplicated`(400)、`StandardHoursNegative`(400)；路线不存在 → 404 |

#### 8.1.2 响应体字段契约（DTO）

所有响应统一包在 `{success, data, errors}` 中（§2.1），下表字段均位于 `data` 内或 `data.items[]` 元素内；`creationTime` 由框架写入，前端只读。

**`MaterialDto`（#1–#5）**

| 字段 | 类型 | 必返 | 说明 |
|---|---|---|---|
| `id` | guid | 是 | 主键 |
| `code` | string | 是 | 物料编码，≤32，租户内唯一 |
| `name` | string | 是 | 物料名称，≤128 |
| `spec` | string? | 否 | 规格型号，≤256 |
| `unit` | string | 是 | 计量单位，≤16 |
| `category` | enum? | 否 | `RawMaterial`/`SemiFinished`/`FinishedGood`；响应固定返回枚举名，请求亦可传已定义序号 `0`/`1`/`2`（D16） |
| `defaultWarehouseId` | guid? | 否 | 默认仓库 |
| `safetyStockQty` | decimal | 是 | 安全库存，精度 18,4，默认 0 |
| `isActive` | bool | 是 | 是否启用 |
| `creationTime` | datetime | 是 | 创建时间（`timestamptz`，带时区偏移） |

**`WarehouseDto`（#6–#10）**：`id`、`code`（≤32）、`name`（≤64）、`parentId`（guid?）、`location`（string?，≤128）、`isActive`（bool）、`creationTime`。

**`WorkshopDto`（#11–#15）**：`id`、`name`（≤64）、`location`（string?，≤128）、`creationTime`。

**`ProductionLineDto`（#16–#20）**：`id`、`name`（≤64）、`workshopId`（guid）、`creationTime`。

**`ProcessRouteDto`（#21–#25）**：`id`、`productMaterialId`（guid）、`name`（≤64）、`description`（string?，≤512）、`creationTime`。

**`ProcessStepDto`（#26–#27）**：`id`、`routeId`（guid）、`sequenceNo`（int）、`stepName`（≤64）、`standardHours`（decimal?，精度 10,2）。

> 分页端点（#1/#6/#11/#16/#21）的 `data` 除 `items` 外固定含 `page`/`pageSize`/`totalCount`（§2.2）；`ListResultDto` 端点（#26）的 `data` 只有 `items`，不含分页三字段。

#### 8.1.3 统一响应包装与分页响应样例

**(1) 列表查询（分页，一条数据）** —— `GET /api/app/materials?Filter=铝&Sorting=code asc&SkipCount=0&MaxResultCount=10`

```json
{
  "success": true,
  "data": {
    "page": 1,
    "pageSize": 10,
    "totalCount": 1,
    "items": [
      {
        "id": "8c2e4a71-5b3d-4e6f-9a08-1c2d3e4f5a6b",
        "code": "RM-AL-001",
        "name": "铝合金板材",
        "spec": "2.0mm*1000mm*2000mm",
        "unit": "张",
        "category": "RawMaterial",
        "defaultWarehouseId": "3f1c2b8e-9a4d-4e21-b7c6-0d5e8f1a2b3c",
        "safetyStockQty": 50.0000,
        "isActive": true,
        "creationTime": "2026-12-15T09:30:00+08:00"
      }
    ]
  },
  "errors": []
}
```

**(2) 单条详情** —— `GET /api/app/materials/8c2e4a71-5b3d-4e6f-9a08-1c2d3e4f5a6b`，`data` 直接是对象，不带 `page`/`pageSize`/`totalCount`：

```json
{
  "success": true,
  "data": {
    "id": "8c2e4a71-5b3d-4e6f-9a08-1c2d3e4f5a6b",
    "code": "RM-AL-001",
    "name": "铝合金板材",
    "spec": "2.0mm*1000mm*2000mm",
    "unit": "张",
    "category": "RawMaterial",
    "defaultWarehouseId": "3f1c2b8e-9a4d-4e21-b7c6-0d5e8f1a2b3c",
    "safetyStockQty": 50.0000,
    "isActive": true,
    "creationTime": "2026-12-15T09:30:00+08:00"
  },
  "errors": []
}
```

**(3) 创建成功（201）** —— `POST /api/app/materials`

请求：

```json
{
  "code": "RM-AL-001",
  "name": "铝合金板材",
  "spec": "2.0mm*1000mm*2000mm",
  "unit": "张",
  "category": "RawMaterial",
  "defaultWarehouseId": "3f1c2b8e-9a4d-4e21-b7c6-0d5e8f1a2b3c",
  "safetyStockQty": 50,
  "isActive": true
}
```

响应 `201`（`data` 为完整 `MaterialDto`，不是仅 `id`）：

```json
{
  "success": true,
  "data": {
    "id": "8c2e4a71-5b3d-4e6f-9a08-1c2d3e4f5a6b",
    "code": "RM-AL-001",
    "name": "铝合金板材",
    "spec": "2.0mm*1000mm*2000mm",
    "unit": "张",
    "category": "RawMaterial",
    "defaultWarehouseId": "3f1c2b8e-9a4d-4e21-b7c6-0d5e8f1a2b3c",
    "safetyStockQty": 50.0000,
    "isActive": true,
    "creationTime": "2026-12-15T09:30:00+08:00"
  },
  "errors": []
}
```

> `201` 由包装过滤器按动作名前缀（`Create*`/`Add*`）判定后写入；`DELETE` 端点为 `void` 动作，返回 `204` 且无响应体，包装过滤器不介入。

#### 8.1.4 错误响应样例

错误体统一为 `{success:false, data:null, errors:[...]}`，`message` 取自 `Mes.Domain.Shared/Localization/Mes/zh-Hans.json`，`{code}` 等占位由 `BusinessException.WithData(...)` 传入（占位填充需在 S4 联调中实测核验，见 §8.1.5-D10）。

**(1) `Mes:Material:InUse`（409）** —— `DELETE /api/app/materials/8c2e4a71-5b3d-4e6f-9a08-1c2d3e4f5a6b`，该物料已被工艺路线引用：

```json
{
  "success": false,
  "data": null,
  "errors": [
    {
      "code": "Mes:Material:InUse",
      "message": "物料 RM-AL-001 已被工艺路线、BOM 或工单引用，不能删除。",
      "details": null
    }
  ]
}
```

**(2) `Mes:Material:CodeDuplicated`（409）** —— `POST /api/app/materials`，编码重复：

```json
{
  "success": false,
  "data": null,
  "errors": [
    {
      "code": "Mes:Material:CodeDuplicated",
      "message": "物料编码 RM-AL-001 在租户内已存在，请更换后重试。",
      "details": null
    }
  ]
}
```

**(3) 鉴权失败（401 / 403）** —— 响应体同样收敛为统一包装：`401` 的 `errors[0].message` 固定为「未提供有效的访问令牌或令牌已过期，请重新登录获取 Token。」，`403` 固定为「当前用户缺少访问该资源所需的权限点。」，由 `MesStatusCodeBodyMiddleware` 在响应体为空时补写，避免前端解析到空 body。`errors[0].code` 由 ABP 授权模块给出、项目未自定义，本次不冻结该值（见 §8.1.5-D14）。

#### 8.1.5 差异与待裁定清单

| 编号 | 类型 | 差异内容 | 处置 |
|---|---|---|---|
| D1 | 文档缺口 | 文档原列 16 个端点，实现原为 32 个（新增车间/产线/工艺路线的单条详情与写操作、工序独立资源 5 个端点等 16 个） | 已按代码在 §8.1.1 补齐；D13/D3 裁定后删除工序独立资源 5 个端点，现为 **27 个** |
| D2 | 文档错误 | 原「新增物料」响应样例只列 `id`/`code`/`name`/`unit`/`isActive` 5 个字段，实现返回完整 `MaterialDto`（10 字段） | 已按实现修正 §8.1.3-(3) |
| D3 | 已裁定（2026-12-15） | 工序列表曾存在两条路径（`/api/app/process-steps` 与 `/api/app/process-routes/{id}/steps`），返回均为 `ListResultDto` 且**不分页**，与 §2.2「列表接口的 data 固定含 page/pageSize/totalCount」的表述不一致 | 裁定：保留唯一路径 `/api/app/process-routes/{id}/steps`（#26），删除独立资源路径；工序子路径为聚合内子集合，**不分页**，§2.2 仅约束分页端点。已按此重写 §8.1.1 |
| D4 | 语义待裁定 | `Filter` 实际匹配字段随资源而异：物料/仓库匹配 `code`+`name`，车间/产线/工艺路线只匹配 `name`；§4.1「对主字段（编码 + 名称）做包含匹配」对无编码的资源不成立 | 列入待裁定：是否在 §4.1 增补按资源的匹配字段表 |
| D5 | 实现待裁定 | 除 `Mes:ProcessStep:NotFound`（工序更新/删除路径实际使用）外，`Material`/`Warehouse`/`Workshop`/`ProductionLine`/`ProcessRoute` 的 `.NotFound` 常量虽已定义并登记到 404 映射，但详情/更新路径实际由 `IRepository.GetAsync` 抛框架 `EntityNotFoundException`，返回 404 却不带对应业务码 | 列入待裁定：是否在应用层统一改为抛业务码 |
| D6 | 文档缺口 | §4.2 未列各资源 `Sorting` 字段白名单，实现中白名单按资源固定（见 §8.1.1 各行） | 列入待裁定：是否在 §4.2 补白名单表 |
| D7 | 阶段限定 | `Mes:Warehouse:InUse` 实现只校验「存在下级仓库」与「被物料 `defaultWarehouseId` 引用」；文档原文另含「流水或台账引用」，对应 M4 聚合尚未落地 | 列入待裁定：M4 落地后需回补引用校验与文档表述 |
| D8 | 已裁定（2026-12-15，已知待补） | `Mes:Material:InUse` 实现只校验「被工艺路线 `productMaterialId` 引用」；本地化文案含「BOM 或工单引用」，BOM(M2)/工单(M3) 引用校验未实现（代码注释已标注后续追加） | 裁定：**不改代码**，在本文档与《需求文档.md》中明示为已知待补项——`Mes:Material:InUse` 当前只覆盖工艺路线引用，BOM(M2)/工单(M3) 落地后回补校验与文案 |
| D9 | 语义待裁定 | 非法 `Sorting` 抛 `AbpValidationException`，返回 400 但无 `Mes:` 前缀业务码，`message` 为中文提示「不支持的排序字段：{field}。请使用 API规范.md §4.2 中该资源允许的排序字段。」 | 列入待裁定：是否登记专用错误码（如 `Mes:Query:InvalidSorting`） |
| D10 | 待验证 | 错误消息中的 `{code}`/`{warehouseId}` 占位依赖 `BusinessException.WithData(...)` 与 ABP 本地化格式化的配合，需在 S4 联调中用真实请求核验替换是否生效 | 列入待裁定：联调验证后确认 |
| D11 | 已裁定（2026-12-15） | 产线删除（#20）与工艺路线删除（#25）原先均不做引用校验（产线不校验工单/报工引用，路线连带删除工序）；需求文档未定义此口径 | 裁定：为 `ProductionLineManager` 与 `ProcessRouteManager` 增加 `EnsureCanBeDeletedAsync`，并在两条删除链路中**真实调用**。M1 阶段两者均无真实可校验引用（工单表属 M3 未落地），方法体内以 `TODO(D11)` 注释标注「待 M3 落地后补工单引用校验」，未编造校验；M3 落地后在方法体内补充引用查询即可，API 契约不变 |
| D12 | 已裁定（2026-12-15，保持现状） | 车间、产线、工艺路线、工序的写操作统一由单个 `Manage` 权限点覆盖（§6.3 已如此定义，与代码一致），无冲突。D13/D3 收敛后工序写操作沿用 `Mes.ProcessRoutes.Manage`，无独立权限点 | 裁定：**不拆分**，权限点保持现状，仅记录 |
| D13 | 已裁定（2026-12-15） | 工序曾同时存在「独立资源」与「路线子路径」两套写入口（#27 与 #30、#31 等价），实现上均落到 `IProcessStepAppService` | 裁定：收敛为**唯一入口** `/api/app/process-routes/{id}/steps`（#26/#27）。已删除 `ProcessStepAppService`/`IProcessStepAppService` 及 `Mes.Application/ProcessSteps`、`Mes.Application.Contracts/ProcessSteps` 目录，删除工序独立资源 5 个端点（原 #28–#32）；DTO 因子路径复用而保留，迁至 `Mes.Application.Contracts/ProcessRoutes/ProcessStepDtos.cs`（namespace `Mes.ProcessRoutes`）；工序读写经 `ProcessRouteAppService.GetStepsAsync`/`CreateStepAsync` 落到 `ProcessRoute` 聚合，其接口方法标记 `[RemoteService(IsEnabled = false)]` 以避免与显式控制器重复暴露 |
| D14 | 已裁定（2026-12-15） | 401/403 统一包装中的 `errors[0].code` 由 ABP 授权模块给出，项目未自定义登记 | 实测补录：401 响应体为 `{"success":false,"data":null,"errors":[{"code":null,"message":"未提供有效的访问令牌或令牌已过期，请重新登录获取 Token。","details":null}]}`，`code` 确为 `null`，仅 `message` 有值。裁定：**不新增自定义错误码**，本文档不冻结 401 的 `errors[0].code` 取值，前端按 HTTP 状态码判定 |
| D15 | 已裁定（2026-12-15） | 《需求文档.md》§10.3-2 原要求「为同一路线追加工序时，`sequenceNo` 与已有工序重复返回业务错误」，但原实现中新增工序（`POST /api/app/process-routes/{id}/steps`、原 `POST /api/app/process-steps`）的 `SequenceNo` 传值被忽略，一律由服务端取当前最大序号 +1 生成，追加时不存在重复可能；`Mes:ProcessStep:SequenceDuplicated` 仅在**更新**工序改号时触发 | 裁定：按需求 §10.3-2 执行——新增工序接受客户端 `sequenceNo`，**未传时**才取当前最大序号 +1（空路线从 1 开始）；传值重复抛 `Mes:ProcessStep:SequenceDuplicated`（400，`.WithData("sequenceNo", …)`）。§8.1.1 #27 与 §8.1.2 已按此更新 |
| D16 | 已裁定（2026-12-16）：字符串枚举 | §8.1 开篇与 §1.2 要求「枚举字段一律传枚举名、响应同样返回枚举名」，但 S4 实测：请求传枚举名（如 `"FinishedGood"`）与传序号（`0`/`2`）均被接受，**响应返回的 `category` 是数字**（实测 `"category": 2`），并非枚举名字符串 | 裁定：**全局启用字符串枚举**，请求侧保持双向兼容。实现：`Mes.HttpApi.Host` 的 `MesHttpApiHostModule.ConfigureJsonEnumSerialization()` 向 MVC `JsonOptions.JsonSerializerOptions.Converters` 注册 `Mes.Json.MesStringEnumConverter`（`src/Mes.HttpApi/Json/MesStringEnumConverter.cs`，`JsonConverterFactory` + 内部泛型转换器），沿用 ABP 既有统一 JSON 配置入口，无分散配置。序列化：枚举字段输出**枚举名**（`category` → `"RawMaterial"`/`"SemiFinished"`/`"FinishedGood"`）；反序列化：接受枚举名（忽略大小写）与**已定义**的整数序号（`0`/`1`/`2`），未定义序号（如 `99`）与未知枚举名抛 `JsonException` → `400`。实测：`GET` 列表/详情 `category` 为字符串；`POST` 传 `"FinishedGood"` 与传 `2` 均 `201` 且响应回显 `FinishedGood`；`PUT` 传字符串 `200`；传 `"NotAValidValue"` 与 `99` 均 `400`。Swagger 中 `Mes.Materials.MaterialCategory` 仍为 `{"type":"string","enum":["RawMaterial","SemiFinished","FinishedGood"]}`，前端解析无需变更。M1 全解决方案仅此 1 个枚举（`src/Mes.Domain.Shared/Materials/MaterialCategory.cs`），无其他枚举受影响。补充：写侧若遇到**库中已存在的未定义枚举值**（历史脏数据），为不影响读取会回退为数字文本输出，属兜底行为，正常路径不会出现 |
| D17 | 实测差异（新发现，待裁定） | D16 实测顺带发现：请求体**模型绑定/校验失败**（如枚举取值非法、字段缺失）返回 `400` 时，响应体为 ABP 默认 `RemoteServiceErrorResponse` 结构 `{"error":{"code":null,"message":"Your request is not valid!","details":null,"validationErrors":[{"message":"…","members":["category"]}]}}`，**未经 §2 的统一包装**（无 `success`/`data`/`errors`），与 §8.1.4 已收敛的 400/401/403 包装不一致 | 列入待裁定：是否在 `MesResponseWrapperFilter` 之外补一处「模型校验失败」响应体重写（或调整 MVC `ApiBehaviorOptions.InvalidModelStateResponseFactory`），使 `400` 也收敛为 `{success,data,errors}`。当前前端需按「`error.validationErrors`」取值，暂不冻结该结构 |
| D18 | 已裁定（2026-12-18）：M2 契约口径 | ① §8.2 原写 `/api/bom/bom-headers`，与 M1 实测的 ABP 自动 API 前缀 `/api/app/...` 不一致；② §3.2 已定义 `reject` 动词但 §8.2 端点清单缺失；③ 多层损耗是否逐层放大、`maxLevel` 默认值、`level` 取值与 `NoActiveVersion` 触发入口均未定义 | 裁定（D-M2-1~D-M2-6，经 Fuljack 2026-12-18 确认）：统一沿用 `/api/app/bom-headers`、`/api/app/bom-lines`（与 M1 同一前缀，`MesUrlControllerNameNormalizer` 归一化 `BomHeader` → `bom-headers`）；补 `POST /api/app/bom-headers/{id}/reject`（`PendingApproval` → `Draft`）；`totalUsage` 逐层累乘 × `Π(1+lossRate)`；`maxLevel` 默认 10、硬上限 20；`level` 取最小层级；按头 id 展开不校验生效状态。§8.2 表格与样例已同步更新 |
| D19 | 已裁定（2026-12-19）：明细子资源化 | D-M2-1 原口径把明细暴露为独立资源 `/api/app/bom-lines`（`BomLineAppService` 自动 API），但 §8.2 契约写的是 `/api/app/bom-headers/{id}/lines`；且端点清单缺批量新增与明细更新两条 | 裁定（D-M2-1 修正，S4 契约冻结）：明细作为 `BomHeader` 聚合内子实体，**不暴露独立资源路径**。`BomLineAppService` 标记 `[RemoteService(IsEnabled = false)]`，新增手写控制器 `Mes.HttpApi/Controllers/BomLinesController.cs`（`[Route("api/app/bom-headers")]`，继承 `MesController`）承载 `GET/POST /{headerId}/lines`、`POST /{headerId}/lines/batch`、`PUT/DELETE /{headerId}/lines/{lineId}`。实测 swagger 已生效：`/api/app/bom-lines` 消失，五条子路径全部注册（分组仍为 `m1-basic`，因 Host 的 `ModuleSwaggerPrefixes` 以 `api/app` 前缀判定，与 BOM 头同组） |

### 8.2 M2 BOM `/api/app`（D-M2-1 裁定：沿用 ABP 自动 API 前缀）

| 方法 | 路径 | 说明 |
|---|---|---|
| `GET` | `/api/app/bom-headers` | BOM 头列表，支持 `Filter`、`productMaterialId`、`status` |
| `GET` | `/api/app/bom-headers/{id}` | BOM 头详情（含明细行） |
| `POST` | `/api/app/bom-headers` | 新建 BOM 头（默认 `Draft`） |
| `PUT` | `/api/app/bom-headers/{id}` | 修改 BOM 头（仅 `Draft` 可改） |
| `GET` | `/api/app/bom-headers/{headerId}/lines` | 明细列表，按 `level`、`creationTime` 升序，不分页 |
| `POST` | `/api/app/bom-headers/{headerId}/lines` | 新增单条明细行，`201` |
| `POST` | `/api/app/bom-headers/{headerId}/lines/batch` | 批量新增明细行，任一不合法整批失败，`201` |
| `PUT` | `/api/app/bom-headers/{headerId}/lines/{lineId}` | 修改明细行（`quantity`/`lossRate`/`bomLevel`） |
| `DELETE` | `/api/app/bom-headers/{headerId}/lines/{lineId}` | 删除明细行，`204` |
| `POST` | `/api/app/bom-headers/{id}/submit` | 提交审批：`Draft` → `PendingApproval` |
| `POST` | `/api/app/bom-headers/{id}/approve` | 审批通过：`PendingApproval` → `Approved` |
| `POST` | `/api/app/bom-headers/{id}/reject` | 审批驳回：`PendingApproval` → `Draft`（D-M2-2 补入） |
| `POST` | `/api/app/bom-headers/{id}/cancel` | 作废：→ `Voided` |
| `POST` | `/api/app/bom-headers/{id}/expand` | 多级展开，返回子件汇总用量 |

**明细为聚合内子资源，无独立资源路径**（D19）：明细的读写入口只有上表 `/api/app/bom-headers/{headerId}/lines/*` 这一套子路径，**不暴露** `/api/app/bom-lines`。实现为手写控制器 `Mes.HttpApi/Controllers/BomLinesController.cs`（`[Route("api/app/bom-headers")]`），`BomLineAppService` 标记 `[RemoteService(IsEnabled = false)]` 关闭自动 API 暴露。权限：查询走 `Mes.Boms`，写操作（新增/批量新增/修改/删除）走 `Mes.Boms.Manage`。状态码：创建 `201`、查询/更新 `200`、删除 `204`；业务异常统一 `403` + `errors[0].code`（ABP `BusinessException` 默认映射，实测非 `400`/`409`），已固化的业务码：明细行不存在 `Mes:Bom:LineNotFound`、非 `Draft` 状态写明细 `Mes:Bom:NotEditable`、子件缺失 `Mes:Bom:ChildMaterialRequired`、空明细提交 `Mes:Bom:LinesRequired`。

**M2-S4 运行时联调结论（2026-12-19）**：上表 BOM 全部端点经 Host 实测通过（47 项断言全绿），关键口径：`GET /api/app/bom-lines` 返回 `404`（D19 已关闭独立资源）；缺失 `lineId` 的 `GET` 返回 `404`，`PUT`/`DELETE` 返回 `403` + `Mes:Bom:LineNotFound`；`submit` 空明细返回 `403` + `Mes:Bom:LinesRequired`；`PendingApproval`/`Approved` 下新增、修改、删除明细均 `403` + `Mes:Bom:NotEditable`；重复版本 `403` + `Mes:Bom:VersionDuplicated`；同产品已有 `Approved` 版本时 `approve` 返回 `403` + `Mes:Bom:ApprovedVersionConflict`；`expand` 的 `maxLevel` 越界返回 `403` + `Mes:Bom:MaxLevelInvalid`（本地化消息占位符 `{min}`/`{max}` 已正确渲染为 `1`/`20`）。

**BOM 多级展开**（需求文档 §11.1 的实现对外暴露）：

```
POST /api/app/bom-headers/{id}/expand
{
  "maxLevel": 10,
  "includeLossRate": true
}
```

响应中 `data.items` 为按物料聚合的用量清单，同一子件跨分支出现时**用量求和**而非取最大值：

```json
{
  "success": true,
  "data": {
    "rootMaterialId": "b1d4e7a2-6f3c-4a89-8e21-7c0d9b2a4f13",
    "rootMaterialName": "成品控制器",
    "items": [
      { "materialId": "a1b2c3d4-0001-4000-8000-000000000001", "materialCode": "SA-FC-001", "materialName": "外壳组件", "level": 1, "totalUsage": 1.0000 },
      { "materialId": "a1b2c3d4-0002-4000-8000-000000000002", "materialCode": "SA-MT-001", "materialName": "电机总成", "level": 1, "totalUsage": 2.0000 },
      { "materialId": "a1b2c3d4-0003-4000-8000-000000000003", "materialCode": "RM-SC-M8", "materialName": "螺丝 M8×20", "level": 2, "totalUsage": 8.0000 }
    ],
    "maxLevelReached": false,
    "reachedLevel": 2
  },
  "errors": []
}
```

- `maxLevelReached`（布尔）表示本次展开是否**因达到 `maxLevel` 而被截断**；`reachedLevel`（整数）表示实际展开到的最深层级。二者分开返回，避免"截断标志"与"深度"混用同一字段（D-M2-7）。

- `totalUsage` 已按 `lossRate` 折算（`includeLossRate=true` 时）；多层嵌套**逐层累乘**：`totalUsage = Σ(各分支 quantity 连乘) × Π(1 + lossRate)`（D-M2-4）。
- `level` 取该物料在展开树中的**最小层级**（多层复用取最浅，D-M2-5）；`maxLevel` 默认 `10`、硬上限 `20`。
- 按 BOM 头 id 展开**不校验生效状态**，允许 `Draft` 试算；`Mes:Bom:NoActiveVersion` 仅在「按产品取生效版本」入口抛出（D-M2-6）。
- 检测到环形引用立即中断并返回 `400 Mes:Bom:CircularReference`，`message` 中列出环路路径。

### 8.3 M3 生产工单 `/api/app`（D-M3-6 裁定：沿用 D-M2-1 的 ABP 自动 API 前缀）

| 方法 | 路径 | 说明 |
|---|---|---|
| `GET` | `/api/app/work-orders` | 工单列表，支持 `Filter`、`status`、`lineId`、日期区间 `plannedStartDateFrom/To` |
| `GET` | `/api/app/work-orders/{id}` | 工单详情 |
| `POST` | `/api/app/work-orders` | 创建工单，自动按 BOM 展开生成领料明细 |
| `GET` | `/api/app/work-orders/{id}/materials` | 领料明细（`requiredQty` / `issuedQty` / `remainingQty`） |
| `POST` | `/api/app/work-orders/{id}/release` | 下达：`Created` → `Released` |
| `POST` | `/api/app/work-orders/{id}/issue` | 领料确认：累加 `issuedQty` 并扣减库存 |
| `POST` | `/api/app/work-orders/{id}/report` | 报工：录入工时与产出 |
| `POST` | `/api/app/work-orders/{id}/complete` | 完工入库：`InProgress` → `Completed` |
| `POST` | `/api/app/work-orders/{id}/close` | 归档：`Completed` → `Closed` |
| `POST` | `/api/app/work-orders/{id}/cancel` | 作废：`Created`/`Released` → `Cancelled` |

创建工单：

```json
POST /api/app/work-orders
{
  "productMaterialId": "b1d4e7a2-6f3c-4a89-8e21-7c0d9b2a4f13",
  "plannedQty": 100,
  "plannedStartDate": "2026-12-15T00:00:00Z",
  "plannedEndDate": "2026-12-20T00:00:00Z",
  "assignedLineId": "c9e8d7f6-1111-4222-8333-444455556666"
}
```

响应中 `orderNo` 由单据编号规则生成（`WO` + `yyyyMMdd` + 5 位流水，需求文档 §6.1），`status` 为 `Created`，同时返回展开后的领料明细条数。

领料确认（可能触发库存并发冲突）：

```json
POST /api/app/work-orders/{id}/issue
{
  "items": [
    { "materialId": "a1b2c3d4-0001-4000-8000-000000000001", "issuedQty": 100.0000, "warehouseId": null }
  ]
}
```

- `warehouseId` 可选（D-M4-16 口径 C）：未传时回落物料主数据 `defaultWarehouseId`，两者皆空 → `404 Mes:Inventory:LedgerNotFound`

- 库存不足 → `409 Mes:Inventory:InsufficientStock`
- 乐观锁版本冲突 → `409 Mes:Inventory:ConcurrencyConflict`，`message` 提示「库存已被其他操作修改，请刷新后重试」

报工：

```json
POST /api/app/work-orders/{id}/report
{
  "stepId": null,
  "actualHours": 36.5,
  "qualifiedQty": 98,
  "defectiveQty": 2,
  "scrapQty": 1,
  "reportTime": "2026-12-18T10:00:00Z"
}
```

`stepId` 为空表示按工单整体报工；传入工序 ID 则为按工序报工（需求文档 §12.2）。首次报工成功后工单自动由 `Released` 进入 `InProgress`。报工数量口径：`qualifiedQty`/`defectiveQty`/`scrapQty` 均非负，`scrapQty` 为不良数子集（`scrapQty > defectiveQty` 返回 `400 Mes:WorkOrder:InvalidReportQty`）且不重复计入实际产出；仅 `qualifiedQty` 累加至工单 `actualOutput`（D-M3-6）。

完工入库：请求体可空，全部校验在后端完成：

| 前置条件 | 不满足时的错误码 |
|---|---|
| 所有工序均已报工 | `Mes:WorkOrder:StepNotReported` |
| 实际产量 ≥ 计划产量 95% | `Mes:WorkOrder:OutputBelowThreshold` |
| 领料已全部核销或审批豁免 | `Mes:WorkOrder:MaterialNotIssued` |

条件满足后在同一 UoW 事务内完成：冲减在制品 → 生成 `InboundRecord` → 增加 `InventoryLedger`（需求文档 §6.3）。请求体为 `{ "warehouseId": "<guid>", "batchNo": "可选，≤32", "unitCost": "可选" }`，`warehouseId` 必填（D-M4-17 口径 A）。`Completed` 状态的工单不可直接删除，撤销走 `Reversal` 反向记录。

### 8.3.1 契约冻结确认（D-M3-7，2026-12-22）

| 方法 | 路径 | 权限点 | 成功码 | 主要业务错误码 |
|---|---|---|---|---|
| `GET` | `/api/app/work-orders` | `Mes.WorkOrders` | 200 | 400 `Mes:Querying:InvalidSorting` |
| `GET` | `/api/app/work-orders/{id}` | `Mes.WorkOrders` | 200 | 404 `Mes:WorkOrder:NotFound` |
| `GET` | `/api/app/work-orders/{id}/materials` | `Mes.WorkOrders` | 200 | 404 `Mes:WorkOrder:NotFound` |
| `POST` | `/api/app/work-orders` | `Mes.WorkOrders.Manage` | 201 | 400 `Mes:WorkOrder:ProductMaterialRequired` / `InvalidPlannedQty` / `InvalidPlannedDateRange` / `OrderNoRequired` / `OrderNoTooLong`；409 `Mes:WorkOrder:OrderNoDuplicated`；403 `Mes:Bom:NoActiveVersion` |
| `POST` | `/api/app/work-orders/{id}/release` | `Mes.WorkOrders.Manage` | 200 | 404 `Mes:WorkOrder:NotFound`；409 `Mes:WorkOrder:InvalidStateTransition` / `Mes:WorkOrder:BomVersionObsolete` |
| `POST` | `/api/app/work-orders/{id}/cancel` | `Mes.WorkOrders.Manage` | 200 | 404 `Mes:WorkOrder:NotFound`；409 `Mes:WorkOrder:InvalidStateTransition` |
| `POST` | `/api/app/work-orders/{id}/issue` | `Mes.Production.Execute` | 200 | 400 `Mes:WorkOrder:IssueItemsRequired` / `MaterialLineNotFound` / `IssueQtyInvalid`；404 `Mes:WorkOrder:NotFound` |
| `POST` | `/api/app/work-orders/{id}/report` | `Mes.WorkOrders.Manage` | 200 | 400 `Mes:WorkOrder:InvalidReportQty`；404 `Mes:WorkOrder:NotFound` / `Mes:ProcessStep:NotFound`；409 `Mes:WorkOrder:InvalidStateTransition` |
| `POST` | `/api/app/work-orders/{id}/complete` | `Mes.Production.Execute` | 200 | 400 `Mes:WorkOrder:MaterialNotIssued` / `OutputBelowThreshold` / `StepNotReported`；404 `Mes:WorkOrder:NotFound`；409 `Mes:WorkOrder:InvalidStateTransition` |
| `POST` | `/api/app/work-orders/{id}/close` | `Mes.WorkOrders.Manage` | 200 | 404 `Mes:WorkOrder:NotFound`；409 `Mes:WorkOrder:InvalidStateTransition` |

冻结口径（后续若变更，须先改本文档再改代码，并在 `模块化开发步骤确认.md` 第 10 章登记）：

1. 路径统一 `/api/app/work-orders`：D-M3-2 冻结清单口径，D-M3-6 裁定沿用 D-M2-1 的 ABP 自动 API 前缀，与 M1/M2 已封版路径风格一致。
2. 动词端点固定 6 个（release / issue / report / complete / close / cancel），不提供 `submit`（D-M3-5）。
3. 状态机：`Created` → `Released` → `InProgress` → `Completed` → `Closed`；`Created`/`Released` → `Cancelled`。`Released` → `InProgress` 由**首次报工**隐式触发，无独立开工端点。终态 `Closed`/`Cancelled` 不受理任何流转，返回 409。
4. 领料仅累加 `issuedQty` 且校验不得超过应领量，不触发状态流转，因此该端点不产生 409（D-M3-3）。
5. 完工前置校验顺序：状态校验（409）→ 领料核销（400 `MaterialNotIssued`）→ 产出阈值 95%（400 `OutputBelowThreshold`）→ 工序报全（400 `StepNotReported`）。
6. `actualHours` / `actualOutput` 为累计值（需求文档 §12.2）；`progressPercent = actualOutput / plannedQty × 100` 保留 2 位小数，`plannedQty ≤ 0` 时返回 0。多工序重复报工会使累计值超过计划产量，`progressPercent` 可能大于 100，展示层自行截断。
7. 状态码归属：`NotFound` → 404；`OrderNoDuplicated` / `OrderNoImmutable` / `InvalidStateTransition` / `BomVersionObsolete` → 409；其余工单业务校验 → 400（与 §5.3 表格一致）。

### 8.4 M4 库存 `/api/app`（D-M4-1 裁定：沿用 D-M2-1 的 ABP 自动 API 前缀）

覆盖表：`app_inventory_ledgers`、`app_stock_transactions`、`app_inbound_records`、`app_outbound_records`、`app_warehouse_locations`。

> 实现状态（2026-12-25）：M4-S1 数据层、S2 领域层（`InventoryManager` 四方法、台账行锁、红冲）、S3 应用层（`InventoryAppService` / `StockTransactionAppService` / `InboundRecordAppService` / `OutboundRecordAppService` 四个应用服务、`InventoryMappingHelper` 冗余字段批量补齐、权限点 `Mes.Inventories` 与 `Mes.Inventories.Adjust` 注册，总数 21）、S4 接口层（`StockTransactionsController` 承载流水查询与盘点调整，其余端点走 ABP 自动 API；`Mes:Inventory:*` 九个错误码中八个在 `MesHttpApiHostModule.ConfigureExceptionStatusCodeMapping` 完成状态码映射，`AdjustNoDifference` 按 D-M4-18 不映射）、S5 前端（`m4/models/inventory.model.ts` + `inventory.service.ts` / `warehouse-location.service.ts` + 台账、流水、入库记录、出库记录、库位五个列表页 + `m4.routes` 懒加载与菜单）已完成；`IssueAsync` / `CompleteAsync` 已按 D-M4-16 / D-M4-17 在同一 UoW 内接入 `DeductAsync` / `ReceiveAsync`。`/api/app/warehouse-locations` 已随 M4-S5 落地（D-M4-20 缺口关闭）：`WarehouseLocationAppService.GetListAsync` 经 `MesHttpApiHostModule.ConfigureConventionalControllers` 自动暴露为 `GET /api/app/warehouse-locations`，权限复用 `Mes.Warehouses`，只读。契约以本节与 §8.4.1 为冻结口径（`CompleteWorkOrderDto` 新增必填 `warehouseId`、可选 `batchNo` / `unitCost`，`IssueWorkOrderItemDto` 新增可选 `warehouseId`）。

| 方法 | 路径 | 权限点 | 说明 |
|---|---|---|---|
| GET | `/api/app/inventories` | `Mes.Inventories` | 库存台账，参数 `materialId`、`warehouseId`、`belowSafetyStock` |
| GET | `/api/app/stock-transactions` | `Mes.Inventories` | 出入库流水，参数 `materialId`、`type`、`referenceDocNo`、时间区间 |
| GET | `/api/app/inbound-records` | `Mes.Inventories` | 入库记录列表 |
| GET | `/api/app/outbound-records` | `Mes.Inventories` | 出库记录列表 |
| POST | `/api/app/stock-transactions/adjust` | `Mes.Inventories.Adjust` | 盘点调整（盘盈生成 `Inbound` + `StocktakeGain`、盘亏生成 `Outbound` + `StocktakeLoss` 并修正台账；差额 0 不写流水，D-M4-21） |
| GET | `/api/app/warehouse-locations` | `Mes.Warehouses` | 库位只读列表，复用 M1 权限点（D-M4-10） |

查询库存台账：
```json
GET /api/app/inventories?materialId=a1b2c3d4-0001-4000-8000-000000000001&Sorting=onHandQty%20asc&SkipCount=0&MaxResultCount=20
```
响应：
```json
{
  "success": true,
  "data": {
    "page": 1,
    "pageSize": 20,
    "totalCount": 1,
    "items": [
      {
        "id": "d4c3b2a1-0001-4000-8000-00000000000a",
        "materialId": "a1b2c3d4-0001-4000-8000-000000000001",
        "materialCode": "SA-FC-001",
        "warehouseId": "3f1c2b8e-9a4d-4e21-b7c6-0d5e8f1a2b3c",
        "onHandQty": 128.0000,
        "reservedQty": 0.0000,
        "availableQty": 128.0000,
        "lastUpdatedTime": "2026-12-13T08:30:00Z"
      }
    ],
    "errors": []
  }
}
```
`items[]` 关键字段：`materialId`、`materialCode`、`warehouseId`、`onHandQty`、`reservedQty`、`availableQty`、`lastUpdatedTime`。

- `availableQty = onHandQty - reservedQty`，为 DTO 计算属性，不落库。
- D-M4-11 口径：本期未启用预占，`reservedQty` 恒为 `0`，`availableQty` 数值上等于 `onHandQty`；前端按两列独立展示，不做「可用量必须小于在库量」的断言。
- D-M4-12 口径：`belowSafetyStock=true` 由仓储层 `JOIN app_materials ON material_id` 过滤 `onHandQty < safetyStockQty`，台账表不冗余安全库存阈值。

盘点调整：
```json
POST /api/app/stock-transactions/adjust
{
  "materialId": "a1b2c3d4-0001-4000-8000-000000000001",
  "warehouseId": "3f1c2b8e-9a4d-4e21-b7c6-0d5e8f1a2b3c",
  "countedQty": 125.0000,
  "reason": "月度盘点差异"
}
```
服务端按 `countedQty - onHandQty` 计算差额，写入 `TransactionType=Adjustment` 流水并同步台账；差额为 0 时不产生流水，返回当前台账快照并附提示文案，不抛异常。

D-M4-8 口径：本期不建独立调整单表，「调整单」由该 `Adjustment` 流水凭证承载，`referenceDocNo` 填 `SA + yyyyMMdd + 5 位流水`（复用 `DocumentNumberGenerator`，`docType=StockAdjust`），`reason` 承载调整原因。

状态码归属：`InsufficientStock`、`ConcurrencyConflict`、`NegativeOnHand`、`ReversalNotAllowed` → 409；`InvalidQty`、`InvalidAdjustQty` → 400；`LedgerNotFound`、`OriginalTransactionMissing` → 404（与 §5.3 对齐，见 D-M4-19）。盘点无差异不抛异常，返回 200 + `data.message`（D-M4-18）。并发失败笔的判定口径见《测试策略.md》T-INV-03（D-M4-3：断言 409 且 `message` 含「刷新后重试」，不锁定单一错误码）。

#### 8.4.1 契约冻结确认（D-M4-18 ~ D-M4-20，2026-12-25）

| 编号 | 裁定内容 | 依据与影响 |
|---|---|---|
| D-M4-18 | 盘点无差异不视为错误：`AdjustAsync` 差额为 0 时不写流水、不取盘点单号，返回当前台账快照（`isChanged=false`、`documentNo=null`）并在 `message` 中带本地化文案 `Mes:Inventory:AdjustNoDifference`，HTTP 仍为 200；该 Key 从错误码状态码映射表移出，不进入 `AbpExceptionHttpStatusCodeOptions` | 需求 §4.17 只要求「同步台账」，无「无差异即报错」要求；前端按 200 + `isChanged` 分支提示，避免把正常业务分支当异常弹错 |
| D-M4-19 | `Mes:Inventory:OriginalTransactionMissing` 统一为 404（原 §8.4 文字写 400、§5.3 表格写 404，两处冲突，以 §5.3 为准）。本期红冲（`ReverseAsync`）未暴露 HTTP 端点，该错误码仅在领域内部使用，映射先登记、待红冲接口开放后生效 | 语义上属「引用的资源不存在」，404 与 `LedgerNotFound` 一致；避免同一资源不存在类错误在 M4 内出现两种状态码 |
| D-M4-20 | `/api/app/warehouse-locations`（库位只读）本轮不交付：`Mes.Application.Contracts/Inventory` 下尚无库位应用服务与 DTO。该端点列为 M4-S5 前置项，与库位管理页一并落地，权限沿用 `Mes.Warehouses`（D-M4-10） | S0 拆解的 S4 交付物只含「出入库接口 + 调整接口 + 台账查询」，不扩范围；缺口显式登记，避免前端开工时才发现端点缺失 |

接口层落地形态：

| 端点 | 承载方式 | 权限点 | 备注 |
|---|---|---|---|
| GET `/api/app/inventories` | ABP 自动 API（`InventoryAppService`） | `Mes.Inventories` | 未禁用自动 API，控制器名 `Inventory` 经 `MesUrlControllerNameNormalizer` 转 `inventories` |
| GET `/api/app/inbound-records` | ABP 自动 API（`InboundRecordAppService`） | `Mes.Inventories` | 同上，转 `inbound-records` |
| GET `/api/app/outbound-records` | ABP 自动 API（`OutboundRecordAppService`） | `Mes.Inventories` | 同上，转 `outbound-records` |
| GET `/api/app/stock-transactions` | 显式控制器 `StockTransactionsController` | `Mes.Inventories` | `StockTransactionAppService` 标 `[RemoteService(IsEnabled = false)]`，避免与显式控制器重复注册同一模板 |
| POST `/api/app/stock-transactions/adjust` | 显式控制器 `StockTransactionsController` | `Mes.Inventories.Adjust` | 方法级 `[Authorize]` 覆盖类级，越权返回 403 + 统一包装 |
| POST `/api/app/stock-transactions/reversal` | 显式控制器 `StockTransactionsController` | `Mes.Inventories.Adjust` | 红字反向（需求文档 §6.3 红冲）；方法级 `[Authorize]` 覆盖类级，权限点复用 `Adjust` 不新增；二次红冲 409 `Mes:Inventory:ReversalNotAllowed` |
| GET `/api/app/warehouse-locations` | ABP 自动 API（`WarehouseLocationAppService`） | `Mes.Warehouses.Default` | 只读契约，仅暴露 `GetListAsync`；D-M4-20 本轮不交付库位维护页面，接口保留以免权限总数变动 |

响应包装由 `MesResponseWrapperFilter` 统一处理，`RemoteServiceErrorResponse` 落为 `success=false` / `data=null` / `errors[]`；控制器 `[ApiExplorerSettings(GroupName = "m4-inventory")]` 与既有 M1–M3 一致声明，Swagger 文档分组仍沿用 M1 的 `api/app` 前缀归集（与 M2/M3 现状相同，分组独立化留待路由前缀整体重构）。

接口层验证（本轮实测，`Mes.EntityFrameworkCore.Tests`）：

| 用例 | 断言内容 |
|---|---|
| `Controller_Name_Should_Map_To_Plural_Kebab_Case`（4 组） | `Inventory` → `inventories`、`InboundRecord` → `inbound-records`、`OutboundRecord` → `outbound-records`、`StockTransaction` → `stock-transactions` |
| `Query_Services_Should_Keep_Conventional_Api_Enabled` | 台账/出入库三个应用服务自动 API 保持开启；流水服务自动 API 已关闭 |
| `StockTransactionsController_Should_Declare_App_Area_Route_And_Swagger_Group` | `[Area("app")]` + `[Route("api/app/stock-transactions")]` + 分组 `m4-inventory` |
| `StockTransactionsController_Endpoints_Should_Match_Frozen_Contract` | GET 无模板附加、POST 模板 `adjust`；读端点 `Mes.Inventories`、写端点 `Mes.Inventories.Adjust` 且两者不同 |
| `All_Controller_Endpoints_Should_Be_Authorized` | 控制器共 3 个端点（`GetListAsync` / `AdjustAsync` / `ReverseAsync`），均声明非空权限点 |
| `Reversal_Endpoint_Should_Be_Post_Reversal_With_Adjust_Policy` | `ReverseAsync` 为 `POST reversal` 且权限点为 `Mes.Inventories.Adjust`（S6 补录端点后新增，M4 契约测试累计 10 项） |
| `WarehouseLocation_Service_Should_Expose_Read_Only_Conventional_Api` | `GET /api/app/warehouse-locations` 自动 API 开启、类级 `[Authorize]` 复用 `Mes.Warehouses.Default`、仅暴露 1 个只读方法（S5 随 D-M4-20 补测） |


### 8.4.2 红字反向端点（M4-S6 补录）

`POST /api/app/stock-transactions/reversal`，权限点 `Mes.Inventories.Adjust`（与盘点调整共用，不新增权限点，权限总数保持 21）。

请求体 `StockReverseInput`：

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| `originalTransactionId` | guid | 是 | 被冲销的原流水 ID；同一流水只允许红冲一次 |
| `reason` | string(≤256) | 否 | 红冲原因，落库到新流水的 `reason` 列并可通过流水接口回显 |

响应 `StockReverseResultDto`：`ledgerId`、`materialId`、`warehouseId`、`onHandQty`（回到原流水发生前的数值）、`reservedQty`（本期恒 0）、`availableQty`、`delta`（与原流水反向）、`documentNo`（红冲单号）、`transactionId`（本次写入的 `Reversal` 流水 ID）。

错误：原流水不存在 → 404 `Mes:Inventory:OriginalTransactionMissing`；来源单据未 `Completed` 或已被红冲 → 409 `Mes:Inventory:ReversalNotAllowed`；无 `Mes.Inventories.Adjust` → 403。原流水与红冲流水在同一条 UoW 内完成，台账、`Reversal` 流水与来源单据状态同事务提交。

### 8.4.3 运行时实测确认（M4-S6，2026-12-25）

鉴权矩阵（真实 Host，验收人 Fuljack）：

| 端点 | 无权限用户 `noperm_m4s6` | `admin` | 无 Token |
|---|---|---|---|
| GET `/api/app/inventories` | 403 | 非 403 | 401 |
| GET `/api/app/stock-transactions` | 403 | 非 403 | 401 |
| POST `/api/app/stock-transactions/adjust` | 403 | 非 403 | 401 |
| POST `/api/app/stock-transactions/reversal` | 403 | 非 403 | 401 |
| GET `/api/app/work-orders` | 403 | 非 403 | 401 |

状态码与字段实测：

| 场景 | 实测结果 |
|---|---|
| 领料超库存（`available=60`、`required=200000`） | 409 `Mes:Inventory:InsufficientStock`，台账与领料明细零变化 |
| 完工红冲 `IN2026122500003` | 生成 `Reversal -10`（`reason=S6 完工入库红冲`），台账 20→10，`documentNo` 正常回填 |
| 二次红冲同一流水 | 409 `Mes:Inventory:ReversalNotAllowed`，台账不变 |
| 盘点无差异 | HTTP 200，`isChanged=false`、`documentNo=null`、不写流水，`message` 携带「盘点无差异」提示（D-M4-18） |
| 流水 `reason` 回显 | `StockTransactionDto` 含 `reason`，接口实测返回调整/红冲时填写的原因 |
| 台账与流水对账 | 原料 85 = 流水合计 85（8 条）；成品 10 = 流水合计 10（5 条） |

本轮补录说明：`POST /api/app/stock-transactions/reversal` 在 S3/S4 已随控制器落地并接入契约测试，但 §8.4 端点表此前仅登记 GET 与 `adjust` 两行，本版补齐该行与 `WarehouseLocation` 只读契约行；`All_Controller_Endpoints_Should_Be_Authorized` 的端点计数同步由 2 修正为 3，并新增 `Reversal_Endpoint_Should_Be_Post_Reversal_With_Adjust_Policy` 用例，M4 契约测试累计 10 项。


### 8.4.4 契约补充冻结（M4-S7，2026-12-26）

**D-M4-21（流水类型三类口径）**：`TransactionType` 枚举维持 `Inbound` / `Outbound` / `Reversal` 三值，盘点调整不引入独立 `Adjustment` 流水类型，其差异以「`Inbound` + `StocktakeGain`（盘盈）/ `Outbound` + `StocktakeLoss`（盘亏）」承载，通过 `referenceDocNo` 的 `SA` 单号、`reason` 与出入库记录来源类型区分。原「四类型均有数据可查」表述作废，回归清单 4.5 已按此修正；`TransactionType.Adjustment` 保持 deprecated 说明。

**D-M4-22（关联单号跳转口径）**：`StockTransaction.referenceDocNo` 为本笔凭证单号（`IN` / `SA`）或来源业务单号（工单号）；`InboundRecord.sourceDocNo` 存工单号或 `SA` 单号，`OutboundRecord.targetDocNo` 对称。前端按来源分派跳转，不做同字段反查：

| 单号 | 去向 |
| --- | --- |
| `WO*` | `/m3/work-orders?filter=<单号>` |
| `SA*` 且 `Outbound` | `/m4/outbound-records?targetDocNo=<单号>` |
| `SA*` 非 `Outbound` | `/m4/inbound-records?sourceDocNo=<单号>` |
| `IN*` | `/m4/inbound-records?warehouseId=<warehouseId>` |

**Swagger 模块分组**：M1–M4 共享 `api/app` 前缀，分组归属改为显式资源段判定（`MesHttpApiHostModule.ModuleSwaggerResourceSegments`）。实测 `v1` 44 paths（库存类 0）、`m1-basic` 30 paths（库存类 0）、`m4-inventory` 7 paths（含 `adjust` 与 `reversal`，可在线调试）。`m2-bom` / `m3-workorder` 仍为 0 paths，作为独立增强项处理。

**并发冲突错误码**：`xmin` 令牌漂移由 `InventoryManager.SaveLedgerAsync` 捕获 `AbpDbConcurrencyException` 转 `Mes:Inventory:ConcurrencyConflict`（409），中文文案「库存已被其他操作修改，本次更新未生效，请刷新后重试。」，不再返回无错误码的框架文案。

## 9. 接口设计自检清单

| 检查项 | 要求 |
|---|---|
| 路径 | 符合 `/api/{module}/{entities}`，无动词混入资源名 |
| 分页 | 列表接口必须支持 `SkipCount` / `MaxResultCount` 且上限 100 |
| 排序 | `Sorting` 字段经白名单校验 |
| 错误 | 所有业务分支返回已登记的 `Mes:*` 错误码，无裸 `500` |
| 鉴权 | 写操作标注 `[Authorize]` 且权限点已登记到 `PermissionDefinition` |
| 文档 | XML 注释齐全，Swagger 分组正确 |
| 事务 | 跨表写入（领料扣减、完工入库）在单个 UoW 内完成 |
| 脏数据 | 请求 DTO 与实体解耦，不接收审计字段与 `TenantId` |

---

## 附录：与需求文档的章节对应

| 本文档章节 | 对应需求文档 |
|---|---|
| §1.1 基础路径 | §2 业务模块范围 |
| §2 统一响应包装 | §8.1 API 契约规范 |
| §5.3 错误码 | §5 枚举与权限、§8.1 自定义异常 |
| §6.4 AntiForgery | §4.2.1 同源部署约束 |
| §8.2 expand | §11.1 BOM 多级展开算法 |
| §8.3 工单动作 | §11.2 状态机、§12.1–12.3 工艺联动 |
| §8.4 库存 | §6.3 完工入库、§11.3 并发扣减 |
