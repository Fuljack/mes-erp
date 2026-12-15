---
AIGC:
    Label: "1"
    ContentProducer: 001191440300708461136T1XGW3
    ProduceID: c17ffae2a79a070f1bcd9299fc0fe054_51ae4d96f6fb11f191f5525400f8a581
    ReservedCode1: O4U18UgtXBe3hnJg+WHquBL4oB2B+yUevqaNckjdAEqlxxaR/8X5BPjSCRm2/Mpge6IVzSCyptj2Hrd4kUV+yYnk60leanuhJW4lrqs+3JfHAXpshDAoiuOxUwYRVopRkMwXaw6AXw91sbqgTUs1w16ZrgNwp1IN/wbjkLfIyr/HBISkbVgCfbavUN4=
    ContentPropagator: 001191440300708461136T1XGW3
    PropagateID: c17ffae2a79a070f1bcd9299fc0fe054_51ae4d96f6fb11f191f5525400f8a581
    ReservedCode2: O4U18UgtXBe3hnJg+WHquBL4oB2B+yUevqaNckjdAEqlxxaR/8X5BPjSCRm2/Mpge6IVzSCyptj2Hrd4kUV+yYnk60leanuhJW4lrqs+3JfHAXpshDAoiuOxUwYRVopRkMwXaw6AXw91sbqgTUs1w16ZrgNwp1IN/wbjkLfIyr/HBISkbVgCfbavUN4=
---

# 轻量 MES 生产制造系统

版本：v3.0｜日期：2026-12-13｜适用技术栈：.NET 10 LTS + ABP.IO Framework 10.x + Angular 20 + PostgreSQL 15+

一款面向初级 .NET 技术面试的轻量级 MES（Manufacturing Execution System，制造执行系统）示例项目，聚焦车间生产执行闭环：**BOM 展开 → 工单下达 → 领料发料 → 报工完工 → 成品入库**，并用库存台账验证账物一致。不包含采购、销售、应收应付、总账凭证等 ERP 财务模块。

---

## 一、功能概览

| 模块 | 编号 | 核心能力 |
|---|---|---|
| 基础数据管理 | M1 | 物料主数据（编码/名称/规格/单位/类别/默认仓库/安全库存）、工艺路线与工序（含标准工时）、车间与产线归属 |
| BOM 管理 | M2 | BOM 头版本控制（Draft/PendingApproval/Approved/Completed/Voided）、父子件明细（用量/损耗率/层级）、**多级展开计算**（任意深度递归汇总） |
| 生产工单管理 | M3 | 工单创建（按 BOM 自动生成领料清单）、下达、领料、报工（按工序或按工单）、完工入库、关闭归档，全流程状态机约束 |
| 库存管理 | M4 | 仓库与库位、实时库存台账（在库/占用/可用）、出入库流水、盘点调整、红字反向 |

### 三项技术亮点

1. **BOM 多级展开**：队列 BFS 迭代展开替代递归，`HashSet` 去重防环形引用死循环，同一子件跨分支出现时用量求和而非取最大值。
2. **工单状态机**：显式 `WorkOrderStateMachine` 收敛全部状态转移规则，`TransitionRule(FromState, ToState, ConditionFunc)` 三要素声明，非法跳转统一拒绝。
3. **库存并发扣减防超卖**：EF Core 层面乐观锁（PostgreSQL `xmin` 并发令牌），UoW 事务内锁定库存行后计算余额，冲突抛业务异常提示刷新重试。

---

## 二、技术栈

| 层次 | 技术选型 | 版本 | 说明 |
|---|---|---|---|
| 运行时 | .NET | 10 LTS | ABP 10.x 绑定 `net10.0`，与 ABP 11.x（`net11.0`）不可混用 |
| 后端框架 | ABP.IO Framework | 10.x | 分层 DDD 模板，模块化装配与依赖注入 |
| 前端框架 | Angular | 20 | ABP 10.x 官方对应的 Angular 版本 |
| 前端 UI | ABP Basic Theme + Bootstrap 5 | 随模板 | 不用 PRO 商业主题（无授权） |
| 数据库 | PostgreSQL | 15+ | 主键 `uuid`，数量金额 `numeric(18,4)`，扩展属性 `jsonb` |
| ORM | EF Core | 10.x | Code First 迁移，参数化查询 |
| 认证授权 | OpenIddict + ASP.NET Core Identity | 随模板 | JWT Token，RBAC 权限模型 |
| 对象映射 | Mapperly | 4.x | 编译期源码生成，替代 AutoMapper |
| 日志 | Serilog | 随模板 | 文件与控制台双输出 |
| 单元测试 | xUnit + FluentAssertions + NSubstitute | 最新稳定版 | 分层测试，不设覆盖率门槛 |
| 部署 | Docker Compose | 任意 | 一键拉起 PostgreSQL 与服务 |

> 技术栈锁定说明：ABP 10.x 与 `.NET 10 LTS`、`Angular 20` 三者必须成套使用。项目脚手架统一由 `abp new Mes -csf -u angular` 生成。

---

## 三、目录结构

```
D:\项目\erp
├── README.md                      本文件
├── docs/                          设计文档
│   ├── 需求文档.md                 v3.0 需求基线（模块/功能/数据模型/验收标准）
│   ├── 数据库设计.md               表级数据字典、ERD、索引设计
│   ├── 架构设计.md                 分层架构、模块装配、时序图、前后端约定
│   ├── 环境搭建.md                 依赖安装、配置项、迁移与启动、故障排查
│   ├── API规范.md                  路由风格、响应包装、错误码、鉴权、Swagger
│   ├── 测试策略.md                 三层测试设计、必测场景清单
│   └── 回归测试清单.md             演示前手工自查清单
└── Mes/                           代码工程（abp new 生成）
    ├── angular/                    Angular 20 前端
    │   ├── src/app/                页面与组件
    │   ├── proxy.conf.json         开发环境 API 代理（同源化，规避 AntiForgery 400）
    │   └── package.json
    ├── aspnet-core/
    │   ├── Mes.sln
    │   ├── src/
    │   │   ├── Mes.Domain.Shared/          枚举、常量、本地化资源、错误码
    │   │   ├── Mes.Domain/                 实体、聚合根、领域服务（状态机/BOM 展开）
    │   │   ├── Mes.Application.Contracts/  DTO、应用服务接口、权限定义
    │   │   ├── Mes.Application/            应用服务实现、Mapperly 映射
    │   │   ├── Mes.EntityFrameworkCore/    DbContext、实体配置、迁移、仓储实现
    │   │   ├── Mes.DbMigrator/             控制台程序：迁移 + 种子数据
    │   │   ├── Mes.HttpApi/                控制器（REST 契约层）
    │   │   ├── Mes.HttpApi.Client/         动态 C# 客户端代理
    │   │   └── Mes.HttpApi.Host/           启动宿主、appsettings、Swagger
    │   └── test/
    │       ├── Mes.Domain.Tests/           领域单元测试
    │       └── Mes.Application.Tests/      应用层测试 + Integration 集成测试
    ├── docker-compose.yml          PostgreSQL 与服务编排
    └── docker-compose.override.yml 本地开发覆盖（端口、卷）
```

> 目录结构对应需求文档 §7。`Mes/` 目录当前尚未生成，需按《环境搭建.md》第 3 章执行脚手架命令后才有实体文件。

---

## 四、五分钟本地启动

前提：已按《环境搭建.md》第 2 章完成 .NET 10 SDK、Node.js、ABP CLI、Docker Desktop 安装。

### 1. 启动数据库

```bash
cd D:\项目\erp\Mes
docker compose up -d postgres
```

确认容器状态为 `healthy`：`docker compose ps`

### 2. 建库与灌入种子数据

```bash
cd aspnet-core
dotnet run --project src/Mes.DbMigrator
```

首次执行会创建 `Mes` 数据库、应用全部 EF Core 迁移，并写入演示数据（车间、物料、三层 BOM、首张工单）与管理员账号。
管理员初始密码取配置项 `Seed:AdminPassword`（`src/Mes.DbMigrator/appsettings.json`，开发值 `Mes@Dev2026!`），也可用环境变量 `Mes__Seed__AdminPassword` 覆盖（映射为 `Mes:Seed:AdminPassword`）；两者都未配置时回退 ABP 默认值。注意 admin 已存在时重跑 DbMigrator 不会覆盖其密码。

### 3. 安装前端 libs（首次 clone 必做）

`wwwroot/libs` 是 `abp install-libs` 生成的前端静态资源，已被 `.gitignore` 排除、**不入库**。首次 clone 后必须执行一次，命令须在含 `package.json` 的 Host 项目目录下运行：

```bash
cd aspnet-core\src\Mes.HttpApi.Host
abp install-libs
```

- 预期产出：`src/Mes.HttpApi.Host/wwwroot/libs`，约 551 个文件 / 9.07 MB
- 漏做的后果：`/Account/Login` 等 MVC UI 页面报 `Could not find the bundle file '/libs/abp/core/abp.css' for the bundle 'LeptonXLite.Global'!`，页面样式与脚本失效；`/api` 接口本身不受影响，不要误判为后端 Bug
- 原因与报错对照详见《环境搭建.md》§6.2

### 4. 启动后端 API

```bash
dotnet run --project src/Mes.HttpApi.Host
```

- API 地址：`https://localhost:44300`（HTTP 重定向端口见 `launchSettings.json`）
- Swagger：`https://localhost:44300/swagger`，四个分组 `m1-basic` / `m2-bom` / `m3-workorder` / `m4-inventory`

### 5. 启动前端

```bash
cd ..\angular
npm install          # 首次执行
npm start
```

- 访问：`http://localhost:4200`
- 使用管理员账号登录（用户名 `admin`，密码为第 2 步设置的种子密码）
- `proxy.conf.json` 已将 `/api`、`/connect` 代理到后端，保证同源，避免写操作被 AntiForgery 拦截返回 400

### 6. 验证闭环

按《回归测试清单.md》第 1 至 4 组走一遍：新建物料 → 建 BOM 并审批 → 建工单并下达 → 领料 → 报工 → 完工入库 → 核对库存台账。

---

## 五、开发进度

项目当前处于**设计文档完成、代码实现未启动**阶段。以下进度如实标注：

| 阶段 | 交付物 | 状态 |
|---|---|---|
| 设计 | 需求文档 v3.0、API 规范、测试策略、回归清单、数据库设计、架构设计、环境搭建 | 已完成 |
| S1 环境与骨架 | ABP 脚手架、Docker Compose、前后端联调通 | 未开始（第 1–2 周） |
| S2 基础数据与 BOM | 物料/BOM/工艺路线 CRUD、BOM 多级展开跑通 | 未开始（第 3–4 周） |
| S3 工单核心闭环 | 创建→领料→报工→完工入库全链路 | 未开始（第 5–7 周） |
| S4 库存联动 | 台账、流水、盘点调整上线 | 未开始（第 8–9 周） |
| S5 打磨与演示 | 缺陷修复、UI 美化、演示数据、录屏 | 未开始（第 10 周） |

阶段划分与周期对应需求文档 §9。每阶段结束做一次内部评审，确认阻塞点消除后再推进。

### 模块完成度

| 模块 | 设计 | 后端 | 前端 |
|---|---|---|---|
| M1 基础数据管理 | 完成 | 未开始 | 未开始 |
| M2 BOM 管理 | 完成 | 未开始 | 未开始 |
| M3 生产工单管理 | 完成 | 未开始 | 未开始 |
| M4 库存管理 | 完成 | 未开始 | 未开始 |

---

## 六、已知限制

1. **单租户假设**：所有业务表实现 `IMultiTenant` 并携带 `TenantId`，但演示环境只用默认租户，多租户切换与租户管理界面未实现。
2. **审批流为单级串行**：ABP Workflow 属 ABP Commercial（PRO）商业模块，不在开源许可范围内，故自研轻量级单级审批（BOM 提交→通过/驳回），不支持并行会签与多级审批。
3. **权限粒度到模块级**：权限点为 `Mes.{资源}.{动作}` 形式，未细化到字段级与数据行级。
4. **无报表与导出服务**：仅页面内查看，不提供 Excel/PDF 导出与打印模板。
5. **无消息队列与异步任务**：库存扣减、完工入库均在同一请求的 UoW 事务内同步完成，未引入 Outbox 或 MQ。
6. **无 CI/CD 流水线**：仅本地 `dotnet test` 与手工发布，测试不引入 Testcontainers，集成测试复用 Docker Compose 中的 PostgreSQL。
7. **性能指标为本地基准**：需求文档 §4.1 的响应时间指标在本地 Docker 单机环境测得，未做集群压测。
8. **移动端仅辅助查看**：不做触屏交互适配，优先 1920×1080 桌面分辨率。

### 后续计划

- 补齐报工的工序级工时归集报表（当前仅汇总到工单维度）。
- 增加 BOM 变更影响分析（改版后提示受影响的在制工单）。
- 引入 Redis 缓存热点物料主数据，降低高频查询压力。
- 视需要补充 GitHub Actions 流水线（build + test 两步）。

---

## 七、文档索引

| 文档 | 内容 | 阅读顺序 |
|---|---|---|
| [需求文档.md](docs/需求文档.md) | 项目定位、四模块功能范围、非功能要求、数据模型、横切机制、项目结构、验收标准、技术亮点 | 1 |
| [架构设计.md](docs/架构设计.md) | 分层架构、ABP 模块装配、项目依赖、三张关键时序图、横切机制落点、前后端交互约定 | 2 |
| [数据库设计.md](docs/数据库设计.md) | ERD、表级数据字典（字段/类型/可空/默认值/索引）、枚举对照、索引设计说明 | 3 |
| [API规范.md](docs/API规范.md) | 基础路径、路由风格、列表参数、响应包装、错误码、鉴权、Swagger、四模块接口清单 | 4 |
| [环境搭建.md](docs/环境搭建.md) | 依赖版本、安装步骤、配置项、迁移与种子、启动命令、Docker Compose、故障排查 | 5 |
| [测试策略.md](docs/测试策略.md) | 三层测试设计、必测场景清单、数据管理、执行门禁 | 6 |
| [回归测试清单.md](docs/回归测试清单.md) | 演示前八组手工自查清单、缺陷记录、轮次登记 | 7 |

文档间章节交叉引用统一以《需求文档.md》章节编号为准。修改任何设计内容时，需同步更新需求文档与相关配套文档，避免口径分裂。

---

## 八、许可证

本项目采用 **MIT License** 发布，可自由用于学习、修改与商业项目。

```
MIT License

Copyright (c) 2026

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

依赖组件许可提示：ABP.IO Framework 为 LGPL-3.0（开源版），Angular 为 MIT，PostgreSQL 为 PostgreSQL License。ABP Commercial（PRO）模块未在本项目中使用，如需引入必须另行购买授权，并注意其许可不允许简单替换后闭源分发。
*（内容由AI生成，仅供参考）*
