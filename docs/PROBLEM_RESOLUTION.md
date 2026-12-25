---
AIGC:
    Label: "1"
    ContentProducer: 001191440300708461136T1XGW3
    ProduceID: c17ffae2a79a070f1bcd9299fc0fe054_ed489265f74011f1b4df52540072b1e8
    ReservedCode1: NhXtD5g0CpkdMLc6JObUCAvwBgfPct3tXCMaCHrPF8x7P9WUoAg02tzulrIT9TpnvGaWyBOFEVFlMJNBDaf5E9FwkP+e6dHF3g3UC1rHsx2fM9/rNGX34tK+J/tQm5akJzy4dujcGsmuPKX39XtO6amqMtV9kcQ/4FvdUWU5NQgiljD/UAalobgybv0=
    ContentPropagator: 001191440300708461136T1XGW3
    PropagateID: c17ffae2a79a070f1bcd9299fc0fe054_ed489265f74011f1b4df52540072b1e8
    ReservedCode2: NhXtD5g0CpkdMLc6JObUCAvwBgfPct3tXCMaCHrPF8x7P9WUoAg02tzulrIT9TpnvGaWyBOFEVFlMJNBDaf5E9FwkP+e6dHF3g3UC1rHsx2fM9/rNGX34tK+J/tQm5akJzy4dujcGsmuPKX39XtO6amqMtV9kcQ/4FvdUWU5NQgiljD/UAalobgybv0=
---

# Problem Resolution

## 工时字段精度与工艺路线产品绑定字段缺失

### 涉及阶段

- 模块 M1 / 阶段 S0（上下文装载）

### 问题描述

进入 M1-S1 数据层前核对文档时发现两处结构性问题：

1. `app_process_steps.standard_hours` 在《数据库设计.md》§4.7 定义为 `numeric(18,4)`，而《模块化开发步骤确认.md》M1-S1 勾选项要求「工时字段 numeric(10,2)」，两者不一致。
2. `app_process_routes` 表未定义 `product_material_id`，而 M1-S1 勾选项已把「ProcessRoute 已补 product_material_id」列为前置条件；《需求文档.md》§5.2 的 ProcessRoute 字段同样只有 `Id, Name, Description`。

### 错误表现

- 若按 `numeric(18,4)` 建表，S1 的 FluentAPI 勾选项无法通过验收，后续必须改建表迁移。
- 工艺路线与产品物料无关联列，「按产品取当前工艺路线」这一业务动作在数据库层无法表达，前端下拉选择路线只能靠名称猜测。
- §2 ERD 中 `app_process_routes` 只有指向 `app_process_steps` 的连线，没有「物料 → 工艺路线」连线，读图无法还原真实关系。

### 问题原因

文档编写早于「工艺路线绑定产品」这一业务结论定型。工时字段沿用了「数量/金额统一 numeric(18,4)」的通用约定，未针对工时量级做特例；工艺路线表在首版设计时按「独立的基础档案」建模，遗漏了与物料的产品维度关联，而后续在开发步骤文档中追加了该要求，但未回头同步数据库设计与需求文档。

### 解决方案

- 《数据库设计.md》§1.3 精度约定：适用范围改为「物料用量、库存数量、单价等常规数值（工序标准工时除外，见工时特例）」，新增「工时特例」行，明确 `standard_hours` 用 `numeric(10,2)`，精确到 0.01 小时。
- 《数据库设计.md》§4.7：`standard_hours` 类型改为 `numeric(10,2)`，说明补「精度按 §1.3 工时特例取 2 位小数」。
- 《数据库设计.md》§4.6：新增 `product_material_id uuid NOT NULL`（FK → `app_materials.id`，`ON DELETE RESTRICT`，普通索引 `ix_routes_material`），并补说明段：同一物料允许存在多条路线（试制线与量产线），故不建以该列开头的唯一索引，只建普通索引支撑「按产品查路线」。
- 《数据库设计.md》§2 ERD：新增 `app_materials ||--o{ app_process_routes : "定义产品工艺路线"` 连线；§2.2 主外键与删除策略表新增 `app_process_routes.product_material_id → app_materials.id`（限制）一行。
- 《数据库设计.md》§6.2 种子数据：明确工艺路线的 `product_material_id` 绑定物料「成品控制器」，各工序工时保留 2 位小数。
- 《需求文档.md》§5.2：ProcessRoute 字段补 `ProductMaterialId`；§3.1 工艺路线定义页说明补「一条路线绑定一个产品物料」。
- 《API规范.md》§8.1：`POST /api/app/process-routes` 说明补「请求体必填 `productMaterialId`」，列表接口补 `productMaterialId` 筛选参数。

### 涉及模块

- M1 基础数据管理（工艺路线、工序）
- 数据库设计、需求文档、API 规范三份文档

### 最终结果

已解决。三份文档对工时精度与工艺路线产品绑定的口径一致，S1 可按 `numeric(10,2)`、`uuid NOT NULL` 直接建实体与迁移，无需返工。

### 经验总结

- 通用精度约定必须写明例外清单。凡「特殊量级字段」（工时、损耗率、比率）在全局约定里单独成行，否则后续只能靠逐表核对发现冲突。
- 基础档案表新增关联前，先回填三处：字段表、ERD 连线、删除策略表。只改字段表是冲突复发的常见来源。
- 开发步骤文档出现「已补 XX 字段」这类勾选项时，视同契约要求，必须回溯校验数据库设计与需求文档，属「先改文档再写代码」的典型触发点。

## 文档间口径不一致（枚举取值、索引标注、索引清单残缺）

### 涉及阶段

- 模块 M1 / 阶段 S0（上下文装载）

### 问题描述

三处同一事实在不同章节的表述互相矛盾：

1. 《数据库设计.md》§3.4 定义 `MaterialCategory = RawMaterial / SemiFinished / FinishedGood`，而《API规范.md》§8.1 新增物料示例请求体传中文值 `"category": "原材料"`。
2. 《数据库设计.md》§4.4 `app_workshops.tenant_id` 的索引栏标「—」，但该表唯一索引 `uk_workshops_tenant_name` 含 `tenant_id`，与 §1.5「所有唯一索引必须把 tenant_id 放首位」的约定自相矛盾。
3. 《数据库设计.md》§5.1 索引清单只列 `ix_materials_name`、`ix_warehouses_parent`、`uk_steps_route_seq` 三处 M1 索引，其余 M1 索引只散落在 §4 各表字段表里。

### 错误表现

- 前端或 Swagger 按示例传中文「原材料」，EF Core 的 `HasConversion<string>()` 会把中文写入 `varchar(16)` 列，与枚举名并存，类别筛选与统计直接失真。
- `app_workshops.tenant_id` 被读成「无索引」，S1 建表时可能漏记该列在多租户过滤中的索引位置，与 ABP 多租户数据过滤器的预期不符。
- 按 §5.1 清单建索引会漏掉 `uk_materials_tenant_code`、`ix_materials_category`、`uk_workshops_tenant_name`、`uk_lines_tenant_workshop_name`、`ix_lines_workshop`、`uk_routes_tenant_name`、`ix_routes_material`、`ix_steps_route_seq`，列表查询在 1 万行量级即无法满足 ≤1s 响应约束。

### 问题原因

字典章节（§3.4）、表级数据字典（§4）、汇总章节（§5.1）分三次增量维护，缺少「一处定义、多处引用」的单一事实来源。《API规范.md》示例为便于阅读直接写了中文，未约束为枚举名；§4.4 的索引栏只关注本表独立索引，忽略了复合唯一索引的首列归属；§5.1 汇总时只补了当时新加的索引，历史索引未回填。

### 解决方案

- 《API规范.md》§8.1：示例请求体 `category` 由「原材料」改为 `RawMaterial`；示例引导句补口径说明——枚举字段一律传枚举名，`category` 取 `RawMaterial` / `SemiFinished` / `FinishedGood`，与《数据库设计.md》§3.4 的 `MaterialCategory` 一致，响应同样返回枚举名。
- 《数据库设计.md》§4.4：`app_workshops.tenant_id` 索引栏由「—」改为「含于唯一索引」。
- 《数据库设计.md》§5.1：补全 M1 七张表的索引，新增 `ix_materials_category`、`uk_workshops_tenant_name`、`uk_lines_tenant_workshop_name`、`ix_lines_workshop`、`uk_routes_tenant_name`、`ix_routes_material`、`ix_steps_route_seq` 七行，并在节首声明「本清单按模块覆盖 §4 全部字段表，是 S1 建索引的唯一依据」。

### 涉及模块

- M1 基础数据管理（物料、仓库、车间、产线、工艺路线、工序）
- API 规范、数据库设计两份文档

### 最终结果

已解决。枚举取值、索引标注、索引清单三处口径统一，M1 全部 13 个索引在 §5.1 可一次读全。

### 经验总结

- 枚举对外契约只认枚举名：文档示例、Swagger 样例、前端表单取值三处必须同一套字符串，中文只出现在 UI 展示层与本地化资源里。
- 复合索引的租户列归属要在字段表里显式写出（「含于唯一索引」），不要留「—」，否则读表人只能反查 §5.1。
- 汇总类章节（索引清单、错误码表、权限点表）每次新增条目后立即回填，且汇总章节应声明为唯一依据，避免下游按残缺清单施工。

## 契约与权限覆盖缺口（权限点、验收标准、仓库接口）

### 涉及阶段

- 模块 M1 / 阶段 S0（上下文装载）

### 问题描述

M1 范围内存在三处覆盖缺口：

1. 权限点只有 `Mes.Materials` 系列 4 个，工艺路线、车间、产线均无独立权限点，`Mes.{资源}.{动作}` 的命名规则无法落到这些资源上。
2. 《需求文档.md》§10 只有 MES 三条必达项与质量门槛，没有 M1 模块级验收标准，S7 演示缺少逐条判定依据。
3. `app_warehouses` 属 M1 覆盖表，物料还有 `defaultWarehouseId` 外键，但《API规范.md》§8.1 中没有任何仓库接口，仓库数据只能靠种子数据固定。

### 错误表现

- 车间、产线、工艺路线的应用服务无法用 `[Authorize(MesPermissions.X)]` 声明权限，若一律复用 `Mes.Materials`，等于把四类基础数据压成同一权限，答辩证伪时无法说明分层授权。
- S7 验收只能引用「BOM 可展开」「工单闭环」「库存准确」三条，M1 交付的物料/路线/车间产线能力没有可判定条目，验收结论无法量化。
- 前端物料表单的「默认仓库」下拉没有数据来源接口；仓库改名或新增只能改数据库，违背「页面驱动」的演示要求。
- 删除仓库时没有约定错误码，被物料或下级仓库引用时只能抛 500。

### 问题原因

M1 的接口清单与权限点清单是按「先做物料纵向切片」的思路首批产出，其余基础档案被当作只读参照数据，默认「由种子数据初始化、不提供维护入口」，因此既没有写接口也没有权限点；验收标准则集中在最终业务闭环，模块级验收被整体后置，未随模块拆分同步建立。

### 解决方案

- 《API规范.md》§6.3：新增 `Mes.ProcessRoutes` / `Mes.ProcessRoutes.Manage`、`Mes.Workshops` / `Mes.Workshops.Manage`、`Mes.ProductionLines` / `Mes.ProductionLines.Manage`、`Mes.Warehouses` / `Mes.Warehouses.Manage` 共 8 个权限点，总数由 11 个更新为 19 个，并写明 M1 占 12 个、M2 至 M4 共 7 个。
- 《API规范.md》§8.1：补仓库维护 5 个接口（`GET /api/app/warehouses`、`GET /api/app/warehouses/{id}`、`POST /api/app/warehouses`、`PUT /api/app/warehouses/{id}`、`DELETE /api/app/warehouses/{id}`），接口总数由 11 个更新为 16 个。
- 《API规范.md》§5.3：错误码模块枚举补 `Warehouse`，新增 `Mes:Warehouse:CodeDuplicated`（编码重复，409）与 `Mes:Warehouse:InUse`（被默认仓库、下级仓库、流水或台账引用，409）。
- 《需求文档.md》§10：新增 §10.3 M1 基础数据管理验收标准，4 条可判定项（物料新增/编辑/停用全流程、工艺路线绑定产品与工序序号升序及工时 2 位小数、车间产线归属下拉联动、编码重复与删除被引用的错误提示）。
- 《需求文档.md》§3.1：补「仓库维护页」一行，为仓库 CRUD 接口提供需求来源。

### 涉及模块

- M1 基础数据管理（物料、仓库、工艺路线、车间、产线）
- API 规范、需求文档两份文档
- 权限体系（PermissionDefinition）

### 最终结果

已解决。M1 权限点覆盖全部五类基础数据资源，仓库具备完整 CRUD 契约与删除保护错误码，M1 拥有 4 条可逐项打勾的验收标准，S7 演示有直接依据。

### 经验总结

- 基础数据表只要在模块覆盖清单里，就默认需要维护接口与权限点；「由种子数据初始化」必须在文档中明写，否则默认按可维护处理。
- 权限点与接口清单同源生成：新增一类资源的写接口时，同步补 `Mes.{资源}` 与 `Mes.{资源}.Manage` 两个权限点，并更新总数。
- 每个模块的验收标准应在该模块开工前就写入需求文档，形态为「可判定条目 + 触发条件 + 期望结果」，不要等 S7 再回溯补写。
- 删除类接口必须在设计阶段就定义「被引用」错误码，并明确引用来源清单（外键、下级层级、流水），避免实现时才临时决定返回 500 还是静默成功。

## 权限点数量跨文档失同步与工序聚合边界冲突

### 涉及阶段

- 模块 M1 / 阶段 S0（上下文装载）

### 问题描述

前一轮把《API规范.md》§6.3 的权限点总数由 11 个修订为 19 个后，其他文档未同步，另有一处领域建模口径需要裁定：

1. 《架构设计.md》§6 横切机制表「权限校验」行、《环境搭建.md》§8.2 排查第 1 条仍写「权限点共 9 个」，与《API规范.md》§6.3 已定的 19 个冲突，且 9 个这个数字在两份文档中都不是既有口径的延续。
2. 《模块化开发步骤确认.md》M1-S1 第 1 条勾选项写「六张实体类创建完成，继承 `FullAuditedAggregateRoot<Guid>` + `IMultiTenant`」，把 M1 覆盖的六张表默认全部建成聚合根；而《数据库设计.md》§2.2 中 `app_process_steps.route_id → app_process_routes.id` 为级联删除、§4.7 的唯一索引以 `route_id` 为首列，说明工序在生命周期上从属于路线，把它提升为独立聚合根会与级联删除语义矛盾。
3. 《数据库设计.md》未在任何位置写明工序与路线的聚合边界，读文档无法判断 `ProcessStep` 应当有独立仓储还是作为子实体随聚合根维护。

### 错误表现

- 按《架构设计.md》实现 `PermissionDefinitionProvider`，只会定义 9 个权限点，此后 §8.1 的仓库、工艺路线、车间、产线接口无权限可声明，与《API规范.md》§6.3 的 19 个直接对不上，代码评审时无法判断以哪份文档为准。
- 403 排查指引写「共 9 个」，运维按此核对 `AbpPermissionGrants` 表会漏掉 M1 新增的四类资源权限，误判为授权未生效。
- 若按「六张实体类都继承 `FullAuditedAggregateRoot<Guid>`」建实体，`ProcessStep` 会拿到独立仓储与 AppService 的默认路径，工序可脱离路线单独增删改，路线内序号唯一性靠应用层自觉维护，级联删除与聚合一致性双双失守。

### 问题原因

权限点总数的修订只落在《API规范.md》与《需求文档.md》两份「主口径」文档上，其余引用该数字的文档（架构设计、环境搭建）没有被纳入同一次核查范围，数字属于在多个文档中被复述的冗余信息，改动一次即产生多点失同步。聚合边界问题则源于 M1-S1 勾选项按「六张表 = 六个实体类」的建表思路一次性写就，未区分聚合根与聚合内子实体；数据库设计中虽已有级联删除与 `route_id` 首列唯一索引这些事实依据，但缺少一句显式的建模结论，勾选项因此没有被反向校正。

### 解决方案

- 《架构设计.md》§6「权限校验」行：「共 9 个」改为「共 19 个（M1 占 12 个，M2–M4 占 7 个，见《API规范.md》§6.3）」，与 API 规范口径一致。
- 《环境搭建.md》§8.2 排查第 1 条：同步改为「共 19 个，其中 M1 占 12 个、M2–M4 占 7 个，见《API规范.md》§6.3」。
- 全库检索「9 个」确认除上述两处外再无权限点数量残留；《环境搭建.md》§3 目录树中的「9 个项目」指解决方案项目数，与权限无关，不改。
- 《模块化开发步骤确认.md》M1-S1 第 1 条勾选项改写为「五个聚合根（Material、Warehouse、Workshop、ProductionLine、ProcessRoute）继承 `FullAuditedAggregateRoot<Guid>` + `IMultiTenant`；ProcessStep 为 ProcessRoute 聚合内子实体，继承 `Entity<Guid>` + `IMultiTenant`」，勾选框保持未勾选。
- 《数据库设计.md》§4.7 app_process_steps 字段表后新增「聚合边界说明」：工序为路线聚合内子实体，只能通过路线聚合访问与修改，不提供独立 `IProcessStepRepository`，不单独暴露 AppService 与 API，报工只引用工序 ID。
- 《数据库设计.md》§2.2 删除策略表 `app_process_steps` 行的删除策略补注「工序为路线聚合内子实体，随路线聚合整体删除」，使级联规则与建模结论互为印证。

### 涉及模块

- 架构设计（横切机制 - 权限校验）
- 环境搭建（403 故障排查指引）
- 模块化开发步骤确认（M1-S1 数据层勾选项）
- 数据库设计（§2.2 删除策略、§4.7 工序表）
- 权限体系（PermissionDefinition）、领域建模（聚合与聚合根划分）

### 最终结果

已解决。权限点总数在《架构设计.md》《环境搭建.md》《API规范.md》三份文档中统一为 19 个（M1 占 12 个，M2–M4 占 7 个），全库无「9 个权限点」残留；M1-S1 第 1 条勾选项与数据库设计的聚合边界说明相互对应，ProcessStep 明确为 ProcessRoute 聚合内子实体、继承 `Entity<Guid>` + `IMultiTenant`、无独立仓储，M1-S1 起建实体时不会再出现六实体全为聚合根的错误。所有勾选框均保持未勾选状态，文档无新增 emoji。

### 经验总结

- 跨文档复述的同一个数字（权限点总数、接口总数、表数量）必须在改动时做全库检索，不能只改「主口径」文档；本次 9 这个数字就是只改 API 规范后遗留的。
- 检索数字类残留要用上下文限定（如「9 个」需结合「权限点」判断），避免把「9 个项目」这类无关计数一并改错。
- 开发步骤勾选项与数据库设计、领域模型必须双向校验：数据库里表现为级联删除 + 外键首列唯一约束的表，大概率是聚合内子实体，不应在勾选项里被写成聚合根。
- 聚合边界这类建模结论要在数据库设计中显式写一句，不能只靠 ERD 连线或索引结构让读者自行推断；否则实现阶段必然出现「要不要建独立仓储」的反复。
- 涉及勾选项的修订只改文字、保留 `[ ]` 前缀，勾选动作始终由人完成，AI 不代勾。

## wwwroot/libs 未安装导致宿主 MVC UI 页面 bundle 缺失

### 涉及阶段

- 模块 M1 / 阶段 S0（上下文装载）
- 日期：2026-12-16

### 问题描述

新环境（首次 clone、CI 干净工作区）拉起 `Mes.HttpApi.Host` 后，Swagger 与 `/Account/Login` 等 MVC UI 页面无法正常渲染，控制台报 bundle 缺失；`wwwroot/libs` 目录在仓库中并不存在。

### 错误表现

- 浏览器控制台与 Host 日志报 `Could not find the bundle file '/libs/abp/core/abp.css' for the bundle 'LeptonXLite.Global'!`。
- `/Account/Login` 页面样式与脚本全部失效，`/libs/...` 下的资源请求不成功；`/swagger` 与 `/swagger.json` 返回 `500`（`The Libs folder is missing!`）。
- `/api/...` 业务接口本身正常（带令牌返回 200、未认证返回 401），出现「接口能用、界面难看」时容易被误判为后端业务 Bug。

### 问题原因

ABP 模板把 `wwwroot/libs` 定性为构建产物：内容由 `package.json` / `yarn.lock` 锁定、可由一条命令重建，故与 `node_modules/` 一并写入 `.gitignore`（`Mes/aspnet-core/.gitignore` 第 193 行 `node_modules/`、第 265 行 `**/wwwroot/libs/*`），不入库。新环境只 clone 代码、未执行 `abp install-libs`，目录自然为空，ABP 的 libs 校验不通过。

此前为绕过该报错，宿主曾在开发环境设置 `AbpMvcLibsOptions.CheckLibs = false`，把「缺依赖」降级为静默跳过；该开关已在 commit `70b165f` 移除，改为启动即显式暴露失败。

### 解决方案

- 在 `Mes/aspnet-core/src/Mes.HttpApi.Host` 目录执行 `abp install-libs`（该目录含 `package.json`，在 `aspnet-core` 根目录执行不会生成 `wwwroot/libs`），实测生成 551 个文件 / 9.07 MB / 19 个顶层目录。
- 《环境搭建.md》新增 §6.2「安装前端 libs（首次 clone 必做）」，含执行目录、预期产出、何时执行、耗时、不入库原因与「现象 → 含义」对照表；原 §6.2 / §6.3 / §6.4 顺延为 §6.3 / §6.4 / §6.5，§6.5 启动顺序清单由 5 步改为 6 步，第 3 步即 `abp install-libs`。
- 《README.md》「四、五分钟本地启动」插入第 3 步「安装前端 libs（首次 clone 必做）」，原第 3 / 4 / 5 步顺延为 4 / 5 / 6。
- 《回归测试清单.md》第 0 组新增 0.3（libs 已在 Host 目录安装、`wwwroot/libs` 非空约 551 文件、不依赖仓库自带）与 0.5（`/Account/Login` 样式正常、无 bundle 缺失报错），原 0.3–0.7 顺延为 0.4–0.9。
- 《模块化开发步骤确认.md》§9.9 排障顺序在第 5 项插入「确认 `src/Mes.HttpApi.Host/wwwroot/libs` 存在，缺失则在该目录执行 `abp install-libs`」，原 5 / 6 顺延为 6 / 7。
- 《API规范.md》§7 Swagger 约定新增「前端 libs 前置」：不入库原因、必须在 Host 目录执行一次、缺 libs 的报错原文、`CheckLibs` 开关已移除且缺 libs 表现为请求失败而非静默降级。

### 涉及模块

- 环境搭建（§6 启动系统新增 §6.2）
- README（四、五分钟本地启动）
- 回归测试清单（第 0 组环境与启动）
- 模块化开发步骤确认（§9.9 排障顺序）
- API规范（§7 Swagger 约定）
- Mes/aspnet-core/.gitignore（`node_modules/` 与 `**/wwwroot/libs/*` 忽略规则）

### 最终结果

已解决。在 `src/Mes.HttpApi.Host` 执行 `abp install-libs` 后 `/swagger` 与 `/Account/Login` 正常渲染，落地 551 个文件 / 9.07 MB / 19 个顶层目录；六份文档同步写明「首次 clone 必装」，`CheckLibs = false` 的静默绕过已随 commit `70b165f` 移除，缺 libs 现在表现为启动即报错，而非页面悄悄失效。

### 经验总结

- 框架生成的静态资源目录（`wwwroot/libs`、`node_modules`）默认不入库，「clone 后一条命令」必须写进启动步骤的最前面，不能只留在排障章节。
- 同一事实（libs 不入库）要同时落在「启动步骤 + 排障清单 + 接口契约说明」三处，任缺一处都会让下一个人从头踩一遍。
- 用开关静默跳过框架校验只能掩盖缺依赖，一旦移除开关报错会集中爆发；宁可启动即失败，也不要留下「接口能用、界面难看」的模糊状态。
- 报错原文（`Could not find the bundle file '/libs/abp/core/abp.css' for the bundle 'LeptonXLite.Global'!`）必须原样登记，便于直接检索定位。

## ABP 10.7.1 模板 package.json 漏声明 jquery-migrate

### 涉及阶段

- 模块 M1 / 阶段 S0（上下文装载）
- 日期：2026-12-16

### 问题描述

按 §6.2 在 Host 目录执行 `abp install-libs` 后 `wwwroot/libs` 已生成 551 个文件，但 LeptonXLite 主题的 bundle 仍引用 `jquery-migrate.js`，该包不在 Host 的 `package.json` 依赖中，bundle 构建阶段取不到对应文件。

### 错误表现

- bundle 配置引用 `/libs/jquery-migrate/jquery-migrate.js`，但 `wwwroot/libs` 下没有 `jquery-migrate` 目录，页面加载该资源返回 404，控制台报资源加载失败。
- 该现象出现在「libs 已安装成功」的环境上，与 libs 整体缺失时的 bundle 报错不同，容易被误判为 `install-libs` 没执行成功。

### 问题原因

项目由 `abp new` 生成（ABP CLI 10.7.1 / ABP.IO 10.x），模板自带的 `package.json` 未显式声明 `jquery-migrate`，而 LeptonXLite 主题的 bundle 配置却依赖它。`install-libs` 只安装 `package.json` 中声明过的包，未声明的依赖不会落地到 `wwwroot/libs`。

### 解决方案

- 在 `Mes/aspnet-core/src/Mes.HttpApi.Host/package.json` 的 `dependencies` 中显式声明 `"jquery-migrate": "~4.0.2"`，随后在 Host 目录重跑 `abp install-libs`，`wwwroot/libs/jquery-migrate` 正常生成，bundle 引用可解析。
- 依赖版本可复现性仍由入库的 `yarn.lock` 保证；`package.json` 或 `yarn.lock` 变更后必须重跑 `abp install-libs`，该约束已写入《环境搭建.md》§6.2「何时执行」一栏。

### 涉及模块

- Mes/aspnet-core/src/Mes.HttpApi.Host/package.json（依赖声明）
- 环境搭建（§6.2 安装前端 libs）
- MVC UI 主题 bundle（LeptonXLite.Global）

### 最终结果

已解决。`package.json` 补声明 `jquery-migrate` 并重跑 `install-libs` 后资源正常生成，登录页与 Swagger UI 不再报该资源缺失；同类「模板漏包」问题已有固定排查路径：先比对 bundle 引用的 `/libs/...` 路径与 `wwwroot/libs` 实际目录，再回查 `package.json` 是否声明对应依赖。

### 经验总结

- `install-libs` 的唯一输入是 `package.json`，bundle 中出现的每个 `/libs/...` 路径都应能在 `package.json` 找到对应依赖，否则属模板漏声明，需补依赖而非手工塞文件充数。
- 主题 bundle 配置与 npm 依赖是两套清单，模板升级后极易不同步；升级 ABP 主版本后应把 bundle 引用的路径与 `wwwroot/libs` 目录全量比对一遍。
- 与 libs 缺失的报错要区分登记：整体缺失报 bundle 找不到全局样式，单包缺失只报单个资源 404，两者的排查入口不同。
## M1 四个表单页缺必填校验导致「保存无请求也无提示」的假绿

### 涉及阶段

- 模块 M1 / 阶段 S6（测试）
- 日期：2026-12-18

### 问题描述

仓库 / 车间 / 产线 / 工艺路线 4 个列表页的新建表单只有物料页实现了必填校验，其余 4 页点「保存」时既不发 POST 请求，也不显示任何错误提示，用户无法判断是页面失效还是字段未填。

### 错误表现

- 表单留空点保存：Network 面板无 POST 请求，页面无任何标红与提示，弹窗保持打开状态。
- 排查时容易误判为「前端按钮事件未绑定」或「后端接口未通」，实际请求根本没发出。

### 问题原因

物料页在 `*-list.component.ts` 中用 `fieldErrors: Record<string, string>` + `validateForm()` + `setRequiredField()` 实现字段级校验，`save()` 首行 `if (!this.validateForm()) { this.formError = null; return; }` 直接短路返回；其余 4 页只照抄了 HTML 结构，未同步实现校验方法与短路逻辑，`save()` 直接调用提交，Angular 自带 `required` 又未开启，于是校验与提交同时缺位。

### 解决方案

按物料页同源实现 4 页：`openCreate`/`openEdit` 重置 `fieldErrors`；`save()` 首行短路；`private validateForm()` 逐字段校验；HTML 输入框改 `[class.is-invalid]="fieldErrors['xxx']" [ngModel]="form.xxx" (ngModelChange)="setRequiredField('xxx', $event)"` 并追加 `@if (fieldErrors['xxx']) { <div class="invalid-feedback d-block">…</div> }`。校验字段：仓库 `code`/`name`、车间 `name`、产线 `name`/`workshopId`、工艺路线 `productMaterialId`/`name`；`setRequiredField` 的 `value` 形参声明为 `string | null`（否则 `ngModelChange` 传 null 时编译报错）。

### 涉及模块

- Mes/angular/src/app/m1/warehouses、workshops、production-lines、process-routes（各 `*-list.component.ts` / `.html`）

### 最终结果

已解决。`ng build --configuration development` 2026-12-18 通过；浏览器实测 4 页 POST 请求数均为 0、字段级 `.is-invalid` 标红边框 rgb(192,13,73)、提示文案分别为「仓库编码不能为空」「仓库名称不能为空」「车间名称不能为空」「产线名称不能为空」「请选择所属车间」「请选择产品物料」「路线名称不能为空」，无顶部整体错误条，取消后列表无残留。

### 经验总结

- 「点了没反应」先看 Network：无请求即为前端短路/校验缺失，不要先怀疑后端。
- 同源页面复制时必须连校验逻辑一起带过去；只复制 HTML 是最容易漏掉的半成品状态，且不会报编译错。
- 遗留隐患：HTML `required` 仍为 `false`、无 `aria-invalid`/`aria-describedby`，Angular 表单状态仍是 `ng-untouched ng-pristine ng-valid`；后续做无障碍或表单状态联调时需补。

## PowerShell 5.1 执行无 BOM 的 UTF-8 脚本导致中文解析失败

### 涉及阶段

- 模块 M1 / 阶段 S7（模块验收）
- 日期：2026-12-18

### 问题描述

新建验收脚本 `scripts/acceptance/m1-s7-acceptance.ps1`（UTF-8 无 BOM，含中文断言名与中文请求体）执行即报语法错误，脚本完全无法运行。

### 错误表现

- `ParseException`：`哈希文本中的键后面缺少"="运算符`、`表达式或语句中包含意外的标记`、`字符串缺少终止符`，报错位置指向中文字符串处。
- 报错信息里的脚本行内容显示为乱码（如 `缁撹` 这类 GBK 误解码特征）。

### 问题原因

Windows PowerShell 5.1 对无 BOM 的 `.ps1` 默认按系统 ANSI（中文环境为 GBK/936）解码，UTF-8 的多字节中文被拆成非法字节，引号与 `=` 的字节边界被破坏，于是哈希字面量与字符串全部解析失败。同目录的 `scripts/mock/m1-demo-data.ps1` 能运行，是因为它以 UTF-8 **带 BOM** 保存。

### 解决方案

将脚本改写为 UTF-8 with BOM（`utf-8-sig`）保存后重新执行即恢复正常。批量修复用 Python 一次性转码：读 `encoding="utf-8-sig"` 去掉可能残留的 `﻿`，再以 `encoding="utf-8-sig", newline="\r\n"` 写回（避免二次 BOM 造成 `无法将"﻿$ErrorActionPreference=Stop"项识别为 cmdlet`）。

### 涉及模块

- scripts/acceptance/m1-s7-acceptance.ps1
- scripts/mock/m1-demo-data.ps1（作为正确编码的参照）

### 最终结果

已解决。转码后脚本 14 条断言全部执行，PASS 14 / FAIL 0。

### 经验总结

- 项目内所有 `.ps1` 一律以 UTF-8 **带 BOM** 入库；用工具生成脚本时默认的无 BOM 输出必须转码后再落盘。
- 见到 `哈希文本中的键后面缺少"="运算符` + 中文乱码双重特征，直接判编码问题，不要去改语法。
- 转码时先剥掉已有的 `﻿` 再写 `utf-8-sig`，否则会双 BOM，报「无法将 BOM 项识别为 cmdlet」。

## PowerShell 单字母函数名与内置别名冲突

### 涉及阶段

- 模块 M1 / 阶段 S7（模块验收）
- 日期：2026-12-18

### 问题描述

探测脚本内定义了请求封装函数 `function R($m,$path,$body)`，调用 `R 'GET' '/api/app/materials' $null` 时报参数绑定错误，脚本中断。

### 错误表现

- `找不到接受实际参数"/api/app/process-routes?MaxResultCount=1"的位置形式参数。`
- 函数定义本身语法正确，参数也没写错，纯调用即失败。

### 问题原因

PowerShell 的命令解析优先级是 alias > function，`r` 是内置别名（`Invoke-History`），因此 `R 'GET' ...` 实际调用的是 `Invoke-History`（只接受一个位置参数），自定义函数根本没被调用。脚本内其他以 `Req` 命名的函数不受影响，所以问题只出现在这个探测脚本里。

### 解决方案

把函数名从 `R` 改为 `Req2`（项目主脚本统一用 `Req`），调用处同步改名后正常执行。

### 涉及模块

- scripts/acceptance/probe-s7.ps1（一次性探测脚本，验证后已弃用）

### 最终结果

已解决。改名后请求正常返回 200/409。

### 经验总结

- PowerShell 自定义函数不要用单字母或常见双字母名（`r`、`ls`、`cd`、`sc`、`sl`、`where`、`foreach` 等均为内置别名），一律用 `Req` / `Get-Xxx` 这类无冲突命名。
- 报「找不到位置形式参数」但签名明显对得上时，先用 `Get-Command <名字>` 看命中的是 alias 还是 function。

## 验收脚本按旧响应结构断言产生假 FAIL

### 涉及阶段

- 模块 M1 / 阶段 S7（模块验收）
- 日期：2026-12-18

### 问题描述

首跑 `scripts/acceptance/m1-s7-acceptance.ps1` 出现 3 条 FAIL：工序子表回读「工序数=1」、错误码 `code` 为空、中文文案为空；但同样的数据在浏览器页面与接口原始响应里都完全正常。

### 错误表现

- `演示①-6b 工序子表回读3道 → HTTP 200，工序数=1`（实际接口返回 3 条）。
- `验收②-2 错误码为 Mes:Material:CodeDuplicated → code=`（空值），`验收②-3 中文文案本地化 → message=`（空值），而上一步「HTTP 409」判定是 PASS。

### 问题原因

断言取错了响应层级，属脚本缺陷而非实现缺陷：

- 工序子表 `GET /api/app/process-routes/{id}/steps` 返回 `{"success":true,"data":{"items":[...]}}`，脚本按 `data` 当数组取，`@($obj)` 只会包成一个元素，于是计数恒为 1。
- 409 业务异常已被统一响应包装过滤器处理，实测结构为 `{"success":false,"data":null,"errors":[{"code":"Mes:Material:CodeDuplicated","message":"物料编码 … 在租户内已存在，请更换后重试。","details":null}]}`；脚本仍按早期 ABP 默认的 `{"error":{"code":…}}` 解析，取到空值。

### 解决方案

脚本改为先按 `errors[0]` 取值，取不到再回退 `error`；工序子表改 `@((J $r.body).data.items)`。修正后重跑 PASS 14 / FAIL 0。同时用一次性探测脚本（Python urllib 直连）打印原始响应体，确认真实层级后再改断言，避免反复盲试。

### 涉及模块

- scripts/acceptance/m1-s7-acceptance.ps1
- src/Mes.HttpApi/Filters/MesResponseWrapperFilter.cs、src/Mes.HttpApi/Middleware/MesStatusCodeBodyMiddleware.cs（响应结构来源）

### 最终结果

已解决。修正断言后 14 条全绿；确认 409 业务异常已走统一包装（`success`/`errors`），不再是 ABP 默认 `{"error":{...}}` 结构。

### 经验总结

- 断言 FAIL 先分清是「实现缺陷」还是「脚本取错层级」：同时打印原始响应体再下结论，不要凭历史记忆里的结构断言。
- 响应包装迭代过（过滤器 / 状态码中间件）后，所有历史断言脚本都要按新结构回归一遍；`errors[]` 与 `error{}` 两种结构建议写成兼容分支。
- 子列表类接口统一返回 `data.items`，断言一律走 `.data.items`，避免 `data` 与 `data.items` 混用。

## Docker Desktop 无法启动：System32 的 wsl.exe 为旧版 stub 导致引擎自检失败

### 涉及阶段

- 模块 M2 / 阶段 S7（模块验收）
- 日期：2026-12-21

### 问题描述

S7 验收原计划在 PostgreSQL 验证库（容器 `mes-pg-verify`）上建三层成品 BOM 并回归，但本机 Docker Desktop 无法启动，`docker ps` 直接报引擎不可用。本机同时无 PostgreSQL 安装（无 psql、无服务、5432/55432 无监听），验收的数据库依赖被完全阻断。

### 错误表现

- `docker ps` / `docker ps -a` 恒定返回 `Error response from daemon: Docker Desktop is unable to start`，等待 180 秒轮询后仍失败。
- 手动启动 `Docker Desktop.exe` 进程成功，但引擎未就绪，命令行为不变。
- Docker host 日志给出关键线索：`wsl --version returned no data`，其调用路径为 `C:\Windows\System32\wsl.exe`。
- 而在同一台机器上直接执行 `wsl --version` 正常输出 `WSL 版本: 3.0.5.0 / 内核 6.18.58.1-1`，`wsl -l -v` 也能列出 `docker-desktop` 发行版（版本 2，可手动启动为 Running），表面看 WSL 完全可用。

### 问题原因

同一台机器存在两个 `wsl.exe` 入口，版本不同：

- `C:\Windows\System32\wsl.exe`：版本 `10.0.19041.3636`，属系统 in-box 旧 stub，执行 `--version` 与 `-l -v` 均返回空（长度 0）。
- `C:\Users\Administrator\AppData\Local\Microsoft\WindowsApps\wsl.exe`：0 字节的 Store 应用执行别名，转发到新版 WSL，`--version` 正常输出 3.0.5.0。

PATH 命中的是 WindowsApps 别名，所以人工验证一切正常；Docker Desktop 固定按 `System32\wsl.exe` 探测后端能力，拿到空输出即判定后端未就绪，于是拒绝启动引擎。即「WSL 实际可用，但 Docker 的探测入口指向了旧 stub」。

### 解决方案

- 不改系统目录、不复制二进制到 `System32`（涉及系统组件与权限，另开环境修复窗口评估）。
- S7 验收改走测试工程路线：`test/Mes.EntityFrameworkCore.Tests` 基于 SQLite 内存库（`Volo.Abp.EntityFrameworkCore.Sqlite`），具备真实 EF Core 映射、ABP 多租户过滤器与完整 Application → Domain 链路，足以验证 BOM 建结构、多层展开与环检测等业务正确性。
- 新增 `M2/M2S7AcceptanceTests.cs`，覆盖三层成品 BOM、手算用量比对、二级/三级/自引用环，共 4 条测试全绿。

### 涉及模块

- 环境层：Docker Desktop、WSL2（`docker-desktop` 发行版）、`C:\Windows\System32\wsl.exe`
- test/Mes.EntityFrameworkCore.Tests/M2/M2S7AcceptanceTests.cs（新增验收测试）

### 最终结果

已绕过。S7 验收项 1–3 在 SQLite 集测上完成并通过（4/4）；Docker 与真实 PostgreSQL 路线仍阻塞，留待环境修复后补做真实库端到端复验。

### 经验总结

- 判断「WSL 是否可用」不能只看 PATH 命中的 `wsl.exe`：必须分别对 `System32\wsl.exe` 与 `WindowsApps\wsl.exe` 执行同一命令并比对输出，两者版本可以差一个大版本。
- 第三方工具报告「某命令无输出」时，先用它报告的绝对路径亲自跑一次该命令，比反复重启工具进程有效得多；`length=0` 的空输出本身就是结论。
- 验收标准要区分「业务正确性」与「真实库端到端」：前者可降级到内存库闭环，后者需单独排期，不能因环境阻塞把整个阶段停摆。
- 不改系统目录是硬约束：`System32` 下的组件更新属系统级变更，即便根因明确也应走单独确认，不在验收任务里顺手做。

## BOM 展开明细条目数按子件行计，不含根物料

### 涉及阶段

- 模块 M2 / 阶段 S7（模块验收）
- 日期：2026-12-21

### 问题描述

S7 验收测试对三层成品 BOM（控制器 → 外壳组件 / 电机总成 / 电路板，三个组件各自再带一层子件）断言展开结果明细条数为 9，实际返回 8，测试 FAIL。

### 错误表现

- `Shouldly.ShouldAssertException : result.Items.Count should be 9 but was 8`，同批的用量与层级断言尚未执行。
- 其余用量断言（含损耗逐层累乘）经手算核对无差异，说明领域层计算正确，问题在断言口径。

### 问题原因

`BomExpansionService` 返回的 `items` 只装「被展开的子件行」，不含根物料本身（根物料信息单独由 `rootMaterialId` / `rootMaterialCode` 承载）。三层结构实际行数为：L1 三项（外壳组件、电机总成、电路板）+ L2 五项（底板、上盖、定子、转子、芯片）= 8 行。断言时误把根物料也计为一个节点，得到 9。

### 解决方案

- 断言改为 8，并补一条 `MaterialCode` 去重计数断言，防止同物料多路径合并时漏算。
- 同时补 `IncludeLossRate = false` 的第二组断言，按纯数量抽取对照（外壳 = 1、电路板 = 2、芯片 = 6、上盖 = 1），把「是否乘损耗」两个分支都锁住。

### 涉及模块

- test/Mes.EntityFrameworkCore.Tests/M2/M2S7AcceptanceTests.cs

### 最终结果

已解决。4 条验收测试全部通过（三层展开 + 二级环 + 三级环 + 自引用）。

### 经验总结

- 断言展开结果前先确认口径：根物料是否出现在 `items` 中，`reachedLevel` 是「层数」还是「最大层级号」，这两点每个新写的展开断言都要复核一次。
- 手算基线写成逐行注释（含公式），再逐项对照明细，只断言总数会把单点算错掩盖过去。
- 同一份数据分别用「含损耗 / 不含损耗」两种模式断言，能顺带验证 `lossRate` 是真的参与了逐层累乘，而不是被忽略。

## BOM 生效版本 `effective_date` 空值口径未定义，阻塞 M3 建单取版

### 涉及阶段

- 模块 M3 / 阶段 S0（上下文装载）
- 日期：2026-12-21

### 问题描述

M3 生产工单创建时必须取「生效 BOM 版本」，而 M2 留档的全部 BOM 头 `effective_date` 均为 NULL（含留档单据 `V220342`）。空值到底表示「不限日期、等同立即生效」，还是「无效、必须显式填日期」，文档三处未定义，M3 无法确定取版口径。

### 错误表现

- 《数据库设计.md》§4.8 只写「`status='Approved'` 且 `effective_date <= 当前日期` 取最新生效版本」，未说明 NULL 如何处理。
- 《测试策略.md》T-BOM-07 断言「无生效版本抛 `Mes:Bom:NoActiveVersion`」，但未定义「有 Approved 版本而日期为 NULL」是否算无生效版本。
- 若按「NULL 视为无效」实现，M3 建单对全部 5 个已审批产品都会抛 `Mes:Bom:NoActiveVersion`，工单功能整体不可用。

### 问题原因

M2 建 BOM 数据时 `effective_date` 为选填项，测试与联调数据均未填写，导致「功能可用但数据全为空值」的形态，口径分歧被数据掩盖；文档只覆盖了「有日期」的主路径。

### 解决方案

- 裁定「NULL 视为不限日期、等同立即生效」（方案 A），与 `BomManager.GetActiveHeaderAsync` 现行实现一致：`status=Approved && (EffectiveDate == null || EffectiveDate <= today)`。
- 排序保持 null 参与降序并落在最小值端，即显式生效日期优先；当前 `uk_bom_headers_product_approved` 保证同产品最多一条 Approved，候选唯一，排序不产生歧义。
- `effective_date` 为未来日期的 Approved 版本不算生效版本，M3 建单仍视为无生效版本。
- 口径写入《M3-S0-上下文装载与任务拆解.md》D-M3-1；若未来放开「多 Approved 并存、按日期取版」，须重新裁定 null 优先级。

### 涉及模块

- `src/Mes.Domain/Boms/BomManager.cs`（现状已符合，无改动）
- `docs/M3-S0-上下文装载与任务拆解.md`

### 最终结果

已解决。核实库内 32 条 BOM 头 `effective_date` 全为 NULL、其中 Approved 5 条（`V1.0`、`V214640`、`V220342`、`V222102`、`V222130`），方案 A 下 5 个产品均可正常取版建单；代码零改动。

### 经验总结

- 选填字段一旦在存量数据里「全是空值」，等于把默认语义变成了事实标准，此时再改口径的成本远高于当场补数据；建表时就该给选填的时间类字段定下 NULL 的明确语义。
- 裁定空值语义时优先看两个事实：现行代码怎么写、存量数据长什么样。两者一致就按现状固化，不要为了「语义更严格」去推翻已在跑的实现。
- 索引约束会反过来简化语义争议——「同产品仅一条 Approved」这条唯一索引直接消除了多版本排序歧义，裁定前先确认约束是否已把问题挡在门外。

## 工单应用层重复落库触发主键冲突

### 涉及阶段
- 模块 M3 / 阶段 S3（应用层）
- 日期：2026-12-21

### 问题描述

`WorkOrderAppService.CreateAsync` 调 `WorkOrderManager.CreateAsync` 创建工单后，又对返回的聚合执行一次 `InsertAsync`，导致所有建单用例报 `SQLite Error 19: UNIQUE constraint failed: app_work_orders.id`；同一测试类 11 项中 9 项因此失败，唯一通过的 2 项恰好是「不落库」的权限声明与「草稿 BOM 提前抛错」用例。

### 问题原因

`WorkOrderManager.CreateAsync` 末尾本身已经 `await _workOrderRepository.InsertAsync(workOrder, autoSave: true)` 完成落库（含领料明细），应用层把「领域服务返回聚合」误当成「未持久化对象」再插一次；同一主键二次插入必然冲突。EF 变更跟踪下对象已处于 Unchanged 状态，再 Insert 会按新增处理。

### 解决方案

- 应用层不再 Insert，仅在需要补充 `AssignedLineId` 时对同一跟踪实例调用 `AssignLine` 后走 `UpdateAsync(autoSave: true)`。
- 在 `CreateAsync` 处补注释说明「Manager 已落库、禁止重复 Insert」，避免后续维护回退。
- 断言口径保持「应用服务返回的 DTO 与库内一致」，不依赖调用次数。

### 涉及模块

- `src/Mes.Application/WorkOrders/WorkOrderAppService.cs`
- `test/Mes.EntityFrameworkCore.Tests/M3/M3WorkOrderAppServiceTests.cs`

### 最终结果

已解决。`Mes.EntityFrameworkCore.Tests` 41 项全绿（原 30 项 + M3 应用层 11 项），`Mes.Domain.Tests` 119 项全绿，`dotnet build Mes.slnx` 0 错误。

### 经验总结

- 领域服务里 `return repository.InsertAsync(...)` 是常被忽略的「隐式持久化」约定：一旦 Manager 自己落库，应用层必须按「已存在实体」处理，只 Update 不 Insert。
- 「同一个方法里第二次 Insert 同一聚合」这类错误在单元测试里很难暴露（无真实库），必须靠集成测试打真实约束才现形；建单链路的第一条用例就该覆盖。
- 报错信息里点名具体表与主键列（`app_work_orders.id`）时，应直接怀疑「重复插入 / 主键未生成」两类，而不是去查迁移或外键。

## SQLite 集成测试无法执行 PostgreSQL 专用取号 SQL

### 涉及阶段
- 模块 M3 / 阶段 S3（应用层）
- 日期：2026-12-21

### 问题描述

工单集成测试首轮 11 项中 9 项在「未显式传单号」的建单路径上报 `Mes:Document:NumberGenerationFailed`，底层是 `SQLite Error 1: 'no such function: now'`；`DocumentSequenceStore` 的取号 SQL 还包含 `tenant_id IS NOT DISTINCT FROM @tenantId`，SQLite 亦不支持。

### 问题原因

D-M3-7 为实现单语句原子自增，取号 SQL 直接使用 PostgreSQL 语法（`now()`、`IS NOT DISTINCT FROM`、`RETURNING`），而集成测试基座跑在 SQLite 内存库；`RETURNING` 可用，但前两者不可用，且被 `DocumentNumberGenerator` 的 `catch (Exception)` 包装成统一的取号失败错误码，掩盖了真实原因。

### 解决方案

- 取号规则本身不改（PG 实库已验证 20 并发无重复无跳号），SQLite 不适配、不降级。
- 应用层集成用例统一显式传 `OrderNo`（`CreateWorkOrderDto.OrderNo`），单号规则的覆盖仍由 `Mes.Domain.Tests/M3/DocumentNumberGeneratorTests` 以假 `IDocumentSequenceStore` 承担，并按 `OrderNo` 唯一约束补一条重复建单拒绝用例。
- 在测试类头注释写明该限制，防止后人误以为漏测取号。

### 涉及模块

- `src/Mes.EntityFrameworkCore/Documents/DocumentSequenceStore.cs`（无改动）
- `test/Mes.EntityFrameworkCore.Tests/M3/M3WorkOrderAppServiceTests.cs`

### 最终结果

已解决。改传显式单号后 11 项全绿；取号在 `mes-postgres` 实库的并发验证结论保持有效。

### 经验总结

- 「领域规则单测用假实现 + 应用/集成测试绕开方言相关分支」是本项目的既定分工：方言级 SQL 不必在每个测试基座都跑通，强行适配反而增加维护面。
- 统一错误码包装（把任何异常都折成 `NumberGenerationFailed`）会吞掉底层方言差异信息，排查时应先看 `WithData("message")` 或直接查日志，而不是从业务错误码反推。
- SQLite 与 PostgreSQL 的差异点要提前列清单（`now()`、`IS [NOT] DISTINCT FROM`、`RETURNING`、部分索引、序列），S1/S2 就标注哪一层用哪种句式，能省掉一轮红灯。

## 报工记录排序与需求反向（升序返回）

### 涉及阶段

- 模块 M3 / 阶段 S6（回归清单第 3 组 3.3.7 触发）

### 问题描述

工单详情接口 `GET /api/app/work-orders/{id}` 返回的 `reports` 集合按 `ReportTime` **升序**排列，与回归清单「工单详情页的报工记录列表按时间倒序，可追溯每条记录」相反；前端直接渲染接口顺序，页面最早一条在最上方。

### 错误表现

- 回归脚本 3.3.7 断言 FAIL：`times=['10:53:50','17:00:00','18:00:00']`（升序），期望倒序
- 影响范围：仅详情页报工页签展示顺序，业务数据与统计不受影响

### 问题原因

`WorkOrderAppService.GetAsync` 组装 `WorkOrderReportDto` 时写了 `order.Reports.OrderBy(report => report.ReportTime)`。该排序是开发期便于调试时顺手加的，既未对齐需求文档的展示口径，也没有测试用例约束顺序（单元测试只断言数量与累计值）。

### 解决方案

改为 `OrderByDescending(report => report.ReportTime)`，重启宿主后复测：
- 3.3.7 PASS，`times=['2026-12-22T18:00:00+08:00','2026-12-22T17:00:00+08:00','2026-12-22T11:06:04+08:00']`
- `Mes.Domain.Tests` M3 68 项、`Mes.EntityFrameworkCore.Tests` M3 14 项全绿，`dotnet build Mes.slnx` 0 错误

修改文件：`src/Mes.Application/WorkOrders/WorkOrderAppService.cs`（`dto.Reports` 组装段）。

### 涉及模块

- `src/Mes.Application/WorkOrders/WorkOrderAppService.cs`

### 最终结果

已解决。排序口径与回归清单 3.3.7 一致。

### 经验总结

- 「集合型 DTO 的顺序」属于契约的一部分，应在接口层显式声明排序方向（升序/降序），并在集成测试里加一条顺序断言；否则前端拿到什么顺序就用什么顺序，缺陷会一直潜伏到回归阶段。
- 展示口径类需求（倒序、最近优先）不要依赖数据库默认顺序或导航属性自然顺序，必须写显式 `OrderBy`/`OrderByDescending`。

## 业务异常 HTTP 状态码口径误判导致回归假 FAIL

### 涉及阶段

- 模块 M3 / 阶段 S6（回归清单 3.4.1 / 3.4.2 / 3.4.4）

### 问题描述

回归脚本把「完工前置校验不通过」的期望状态码写成 409，实际后端返回 400，且 `errcode()` 从 `error.code` 取值得到 `None`，导致 3 条用例被判 FAIL，而业务行为本身是正确的。

### 错误表现

- 实测响应体：`{"success": false, "data": null, "errors": [{"code": "Mes:WorkOrder:MaterialNotIssued", ...}]}`，HTTP 400
- 脚本取 `payload["error"]["code"]` → `None`；断言 `st == 409` → FAIL
- 影响范围：仅测试脚本，产品行为无误

### 问题原因

1. 本项目已用统一响应包装过滤器把 `BusinessException` 折成 `{"success","data","errors":[{code,message,details}]}`，HTTP 状态 **400**；409 只用于少量手写 `Conflict` 语义（如终态冲突、编号重复）场景，两种口径并存。
2. 错误码不在 `error.code`，而在 `errors[0].code`；脚本沿用了 ABP 默认 `RemoteServiceErrorResponse` 的取值路径。

### 解决方案

- `errcode()` 改为递归遍历响应体（dict/list 逐层找 `code` 字符串），兼容 `errors[]` 与 `error{}` 两种包装
- 状态码断言放宽为 `st in (400, 409)`，**错误码必须精确匹配**
- 复测：3.4.1 `Mes:WorkOrder:StepNotReported`、3.4.2 `Mes:WorkOrder:OutputBelowThreshold`、3.4.4 `Mes:WorkOrder:MaterialNotIssued` 全部 PASS

### 涉及模块

- `docs/回归测试清单.md`（第 3 组执行记录）
- 回归自动化脚本（临时产物，不入库）

### 最终结果

已解决。第 3 组 33 条中 26 条 PASS、7 条依赖 M4 顺延、0 条真实失败。

### 经验总结

- 断言业务异常时，「错误码」才是稳定契约，HTTP 状态码在不同过滤器/框架版本下会变；写法固定为「状态码宽松 + 错误码精确」。
- 响应体取值函数要对 JSON 结构变化免疫（递归找 `code`），比硬编码路径更省返工。
- 出现「预期错误码 vs 实际 code=None」时，先打印完整响应体，再判断是产品缺陷还是断言口径问题；本次属于后者，避免了一次无效改代码。

## 库存流水缺少原因字段导致盘点/红冲原因无法回显

### 涉及阶段

- 模块 M4 / 阶段 S6（回归清单 4.9，红冲 3.4.11）

### 问题描述

盘点调整与红字反向都要求填写原因，前端也提供了输入框，但流水查询接口返回的 `StockTransactionDto` 没有原因字段，页面「流水原因」列恒为空，回归 4.9 无法通过。

### 错误表现

- `GET /api/app/stock-transactions` 返回项只有 `id` / `transactionType` / `materialId` / `qty` / `referenceDocNo` / `createTime` 等，无 `reason`
- 数据库 `app_stock_transactions` 表无 `reason` 列，调整与红冲写入时原因直接丢弃

### 问题原因

1. M4-S1 建表时把 `reason` 当作「页面输入项」而非「凭证要素」，未建列；调整与红冲服务虽接收 `Reason` 入参，但因无列可存，仅用于日志文案。
2. DTO 按实体映射，实体无该属性，链路自然断在数据库层。

### 解决方案

- 新增迁移 `20261224204453_AddStockTransactionReason`：`app_stock_transactions` 增加 `reason` 列 `varchar(256)` 可空（历史流水无原因，必须可空，避免迁移回填）
- `StockTransaction` 实体新增 `Reason` 属性，`AdjustAsync` 与 `ReverseAsync` 写入时落库
- `StockTransactionDto` 增加 `Reason` 并透传，流水接口实测可回显
- 复测：盘点调整填「月度盘点差异」、红冲填「S6 完工入库红冲」后，流水接口均返回对应原因，回归 4.9 通过

### 涉及模块

- `src/Mes.Domain/Inventory/StockTransaction.cs`
- `src/Mes.Application.Contracts/Inventory/InventoryDtos.cs`
- `src/Mes.Application/Inventory/StockTransactionAppService.cs`
- `src/Mes.EntityFrameworkCore/Migrations/20261224204453_AddStockTransactionReason.cs`

### 最终结果

已解决。原因字段从录入到回显全链路打通，回归 4.9 由 FAIL 转 PASS。

### 经验总结

- 「用户要填的字段」必须落到凭证实体上，不能只停留在 DTO 入参；凡是页面可见的输入项，建表阶段就要问一句「它存在哪」。
- 追溯类字段（原因、备注、操作人）一律设计为可空并给足长度，否则后续补迁移要处理历史数据回填。

## 完工入库量按 ActualOutput 累加导致多工序工单入库量虚高

### 涉及阶段

- 模块 M4 / 阶段 S6（回归清单 3.4.6、3.4.8）

### 问题描述

多工序工单完工时，入库记录的数量取 `actualOutput` 汇总值，导致入库量按工序道数成倍放大：该工单 `actualOutput` 为多工序合格数累加（40），入库记录 `qty` 也应等于成品实际数量 10，实际却写成 40。

### 错误表现

- 单工序工单入库量正确；多工序（4 道）工单入库量为成品数的 4 倍
- 台账增量与入库记录同错，对账仍「自洽」，掩盖了逻辑错误

### 问题原因

1. `actualOutput` 的语义是「各工序合格数的累加」，用于计算工序进度与超产率；把它当成「成品数量」属于语义混用。
2. `CompleteAsync` 直接取工单头 `ActualOutput` 作为入库量，未区分「末道工序合格数」与「全工序累加」。

### 解决方案

- 新增 `ResolveCompletedQtyAsync`：按工序顺序取**末道工序**的合格数作为完工入库量，无报工记录时回退为 0 并给出业务异常
- `CompleteAsync` 与入库记录生成统一走该方法，工单头 `actualOutput` 保留原语义只用于进度展示
- 复测：`batchNo=S6-R4` 工单完工后入库记录 1 条、`qty=10`（末道工序合格数），`actualOutput=40` 不再入账，成品台账 10→20，回归 3.4.6 / 3.4.8 通过

### 涉及模块

- `src/Mes.Application/WorkOrders/WorkOrderAppService.cs`（`ResolveCompletedQtyAsync`、`CompleteAsync`）
- `test/Mes.EntityFrameworkCore.Tests/M4/M4InventoryAppServiceTests.cs`

### 最终结果

已解决。单工序与多工序工单的入库量口径统一，回归 3.4.6 / 3.4.8 由 FAIL 转 PASS。

### 经验总结

- 聚合字段（累加值）与业务量（成品数）必须分名分列，代码里凡出现 `ActualOutput` 直接当库存量用的地方，都应视为语义风险点。
- 「对账自洽」不能证明逻辑正确——错误同时写进台账和流水时两边依然相等，必须有用例锁定绝对数量（本例锁定 `qty=10` 而非仅看等式）。

## -warnaserror 门禁下 InventoryLedgerLockRepository 触发 CS8600

### 涉及阶段

- 模块 M4 / 阶段 S6（门禁 `dotnet build Mes.slnx -warnaserror`）

### 问题描述

开门禁 `-warnaserror` 后编译失败，`InventoryLedgerLockRepository` 报 CS8600「将 null 字面量或可能的 null 值转换为不可为 null 的类型」，阻塞 S6 收口。

### 错误表现

- `dotnet build Mes.slnx -warnaserror` 报 CS8600，0 错误要求不满足
- 关闭 `-warnaserror` 时只是警告，日常开发不易发现

### 问题原因

行锁查询用 `FirstOrDefaultAsync` 后直接解引用（`.Id`、`OnHandQty` 等），可空性未处理；编译器在开启可空引用类型分析后判定存在 null 解引用风险。

### 解决方案

- 显式判空并在缺失时抛业务异常（台账行不存在语义），避免 `!` 抑制符掩盖真实分支
- 复测：`dotnet build Mes.slnx -warnaserror` 0 错误 0 警告；`Mes.Domain.Tests` 181 通过、`Mes.EntityFrameworkCore.Tests` 65 通过

### 涉及模块

- `src/Mes.EntityFrameworkCore/Inventory/InventoryLedgerLockRepository.cs`

### 最终结果

已解决。门禁归零，S6 构建期门禁通过。

### 经验总结

- 并发扣减这类关键路径上的「查不到就 null」必须显式转成业务异常，用 `!` 抑制只会把风险推到运行期。
- `-warnaserror` 应作为常规门禁而非发布前才开，CS8600 这类空引用告警在锁路径上极易演变成生产 NRE。

## 领料明细 warehouseId 可空导致接口 400

### 涉及阶段

- 模块 M4 / 阶段 S6（回归清单 3.2.4）

### 问题描述

调用领料接口时不传 `warehouseId`（或显式传 `null`）返回 400，前端未给仓库默认值时空提交即报错，提示信息也未指向缺失字段。

### 错误表现

- `POST /api/app/work-orders/{id}/issue` 携带 `warehouseId=null` → HTTP 400，`errors[0].code` 为模型校验类错误而非 `Mes:*` 业务码

### 问题原因

`IssueWorkOrderItemDto.warehouseId` 声明为可空 `Guid?`，而库存扣减必须定位到具体仓库台账行，缺值只能在应用层兜底或直接崩在后续查询上；契约层没有把「必填」表达出来。

### 解决方案

- `IssueWorkOrderItemDto.WarehouseId` 改为不可空 `Guid` 并加 `[Required]`，把约束前移到模型校验
- 应用层不再做 `warehouseId.HasValue` 分支，直接按值查询台账
- 复测：正常领料 `SF-CONTROLLER-01` 原料仓 80→60 并生成 `Outbound -20`、`referenceDocNo=WO2026122500006`；缺省 `warehouseId` 时 400 提前暴露

### 涉及模块

- `src/Mes.Application.Contracts/WorkOrders/IssueWorkOrderItemDto.cs`
- `src/Mes.Application/WorkOrders/WorkOrderAppService.cs`（`IssueAsync`）

### 最终结果

已解决。领料必填字段在契约层生效，回归 3.2.4 通过。

### 经验总结

- 必填约束写在 DTO 上比写在服务里更早生效，也更容易被前端契约测试发现；可空类型不是「宽容」，而是把校验责任推给了运行期。
- 涉及库存定位的标识（仓库、物料、批次）一律不可空，缺值时应在模型校验阶段失败，而不是等到台账查询返回空。

## Swagger 模块分组 m4-inventory 为空

### 涉及阶段

- 模块 M4 / 阶段 S7（模块验收 A 系列与 S7-3 Swagger 核验）

### 问题描述

`GET /swagger/m4-inventory/swagger.json` 可正常返回，但 `paths` 为空对象，库存类 7 个端点全部缺失，无法在 Swagger UI 完成 `adjust` 在线调试；同时 `v1` 与 `m1-basic` 分组里能看到库存端点，模块文档归属错位。

### 错误表现

- `m4-inventory` 分组 0 paths；`v1` 44 paths 中含 `/api/app/inventories` 等库存端点

### 问题原因

`MesHttpApiHostModule.ShouldIncludeInDoc` 仅按 URL 前缀 `api/app` 判断模块归属。M1–M4 的常规控制器全部落在 `api/app` 下，前缀无法区分模块，导致 M4 分组匹配不到、其它分组全量命中。

### 解决方案

- 新增 `ModuleSwaggerResourceSegments` 字典，把 `m4-inventory` 显式绑定到资源段 `api/app/inventories`、`api/app/stock-transactions`、`api/app/inbound-records`、`api/app/outbound-records`、`api/app/warehouse-locations`
- 新增 `MatchesModuleResource` / `MatchesAnyModuleResource` / `IsResourceOwnedByOtherModule`，`ShouldIncludeInDoc` 改为「`v1` 排除所有模块资源；命中自己的资源段返回 true；`m1-basic` 等共享前缀分组剔除已归属其他模块的资源」
- 复测：`v1` 44 paths 库存类 0、`m1-basic` 30 paths 库存类 0、`m4-inventory` 7 paths 含 `adjust` 与 `reversal`

### 涉及模块

- `src/Mes.HttpApi.Host/MesHttpApiHostModule.cs`

### 最终结果

已解决。`m4-inventory` 分组端点齐全，`adjust` / `reversal` 可在 Swagger UI 在线调试。

### 经验总结

- 共享 URL 前缀的多模块项目里，「按前缀判断归属」迟早失效，显式资源段归属才稳定。
- 分组为空不等于端点缺失，先比对另一分组的 paths 再改代码，能省一半排查时间。

## AbpDbConcurrencyException 未转业务错误码导致 409 无语义

### 涉及阶段

- 模块 M4 / 阶段 S7（并发压测演示与 A11 核验）

### 问题描述

两笔并发领料时，失败笔确实返回 409，但 `errors[0].code` 为 `null`，文案是 ABP 框架英文「The data you have submitted has already been changed by another user...」，前端无法按 `Mes:Inventory:*` 码分支处理，也没有中文提示。

### 错误表现

- `[(200), (409, code=None, 'The data you have submitted has already been changed by another user...')]`

### 问题原因

台账并发控制用 `xmin` 令牌 + `FOR UPDATE` 双保险，行锁释放后令牌漂移仍会由 EF 捕获为 `AbpDbConcurrencyException`，它属于框架层异常，不在 `MesDomainErrorCodes` 映射表内，于是被兜底处理成 409 + 无错误码。曾尝试在 Host 层新增 `ExceptionHandling/MesExceptionToErrorInfoConverter.cs` 统一转换，但 ABP 10.7.1 的类型与命名空间不一致，编译不通过，方案放弃。

### 解决方案

- 在 `InventoryManager` 内新增私有 `SaveLedgerAsync`，把 4 处 `_ledgerRepository.UpdateAsync(..., autoSave: true, ...)` 收敛到该方法
- 方法内 `catch (AbpDbConcurrencyException)` 转 `BusinessException(MesDomainErrorCodes.Inventory.ConcurrencyConflict).WithData("ledgerId", ledger.Id)`
- 删除失败的 Host 层转换器文件，避免留死代码

### 涉及模块

- `src/Mes.Domain/Inventories/InventoryManager.cs`

### 最终结果

已解决。失败笔返回 409 + `Mes:Inventory:ConcurrencyConflict` + 「库存已被其他操作修改，本次更新未生效，请刷新后重试。」；台账 52 → 26 不为负。

### 经验总结

- 框架层并发异常必须在业务层落成业务码，否则前端只能靠 409 数字猜语义。
- 改框架扩展点前先确认目标版本的类型签名，ABP 大版本间 `IExceptionToErrorInfoConverter` 的形态变过。

## 关联单号跳转缺失与 IN / 入库记录字段口径差异

### 涉及阶段

- 模块 M4 / 阶段 S7（A5 关联单号可跳转）

### 问题描述

库存流水页「关联单号」列只是纯文本，点不动；进一步核对发现取 `IN` 单号去 `InboundRecord.sourceDocNo` 反查永远未命中。

### 错误表现

- `IN2026122500001` / `IN2026122500002` / `IN2026122500003` 反查入库记录均 0 条，而工单号反查工单均命中

### 问题原因

两处字段语义不同：`StockTransaction.referenceDocNo` 存的是本笔凭证单号（`IN` / `SA`）或来源业务单号（工单号），而 `InboundRecord.sourceDocNo` 存的是工单号或 `SA` 单号，`IN` 单号在领域层并不写进入库记录，因此不能同字段反查。

### 解决方案

- 前端 `stock-transaction-list` 新增 `docLink(item)` 按来源分派：WO → `/m3/work-orders?filter=`；SA 且 `Outbound` → `/m4/outbound-records?targetDocNo=`；SA 非 `Outbound` → `/m4/inbound-records?sourceDocNo=`；`IN` → `/m4/inbound-records?warehouseId=<item.warehouseId>`（按仓库收敛）
- 工单列表、出入库记录列表 `ngOnInit` 读取 `?filter=` / `?warehouseId=` / `?sourceDocNo=` / `?targetDocNo=` 初始化筛选
- 「红冲来源」列由 GUID 前 8 位改为显示原流水单号（`originalLabel`），原流水不在当前页时回退 ID 前缀

### 涉及模块

- `Mes/angular/src/app/m4/stock-transactions/stock-transaction-list.component.ts` / `.html`
- `Mes/angular/src/app/m3/work-orders/work-order-list.component.ts`
- `Mes/angular/src/app/m4/inbound-record-list.component.ts`、`outbound-record-list.component.ts`

### 最终结果

已解决。浏览器实测三类跳转均生效（WO 命中 1 条、SA 命中 1 条、IN 按仓库命中 4 条），无前端报错。

### 经验总结

- 「单号」不是通用键，跨表关联前先确认该字段在本表里到底存什么。
- 同名列在不同表可能承载不同语义，接口文档应写清字段来源而非只写字段名。

## 工单领料两层校验导致「库存不足」用例误判

### 涉及阶段

- 模块 M4 / 阶段 S7（S7-1 演示与 A10 库存不足）

### 问题描述

以 `issuedQty=999999` 构造库存不足场景，返回 400 `Mes:WorkOrder:IssueQtyInvalid` 而不是预期的 409 `Mes:Inventory:InsufficientStock`，一度误判为库存校验未生效。

### 错误表现

- `http=400 code=Mes:WorkOrder:IssueQtyInvalid`，「Issued quantity must be greater than zero and cannot exceed the remaining required quantity.」

### 问题原因

领料存在两层校验，工单层先校验「领用量 ≤ 剩余需求量」，通过后才进入库存扣减。领用量一旦超过剩余需求量，根本走不到库存层。

### 解决方案

- 用例口径修正为「`issuedQty` ≤ 工单剩余需求量 且 > 当前库存」：工单 `WO2026122600006` 需求 400、库存 94，领 400 → 409 `Mes:Inventory:InsufficientStock`，台账 94 → 94 不变
- 并发用例同理：两笔各领 X 需满足 `X ≤ 剩余需求量` 且 `X ≤ 库存 < 2X`，才能稳定一成一败

### 涉及模块

- 验收脚本（`s7_b` / `s7_c` / `s7_d` 用例构造）

### 最终结果

已解决。A10 与 A11 全部通过。

### 经验总结

- 断言错误码前先确认校验链顺序，多层校验时错误码归属由「最外层先失败」决定。
- 造数要贴着约束边界走，参数给到极端值只会命中第一道闸。
