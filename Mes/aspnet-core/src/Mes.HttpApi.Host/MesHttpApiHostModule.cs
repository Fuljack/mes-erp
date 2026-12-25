using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Net;
using Mes.Conventions;
using Volo.Abp;
using Mes.EntityFrameworkCore;
using Mes.Filters;
using Mes.Middleware;
using Mes.MultiTenancy;
using Volo.Abp.AspNetCore.Mvc.UI.Theme.LeptonXLite;
using Volo.Abp.AspNetCore.Mvc.UI.Theme.LeptonXLite.Bundling;
using Microsoft.OpenApi;
using OpenIddict.Validation.AspNetCore;
using Volo.Abp.Account;
using Volo.Abp.Account.Web;
using Volo.Abp.AspNetCore.MultiTenancy;
using Volo.Abp.AspNetCore.ExceptionHandling;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.Mvc.UI.Bundling;
using Volo.Abp.AspNetCore.Mvc.UI.Theme.Shared;
using Volo.Abp.AspNetCore.Serilog;
using Volo.Abp.Autofac;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;
using Volo.Abp.Security.Claims;
using Volo.Abp.Swashbuckle;
using Volo.Abp.UI.Navigation.Urls;
using Volo.Abp.VirtualFileSystem;

namespace Mes;

[DependsOn(
    typeof(MesHttpApiModule),
    typeof(AbpAutofacModule),
    typeof(AbpAspNetCoreMultiTenancyModule),
    typeof(MesApplicationModule),
    typeof(MesEntityFrameworkCoreModule),
    typeof(AbpAspNetCoreMvcUiLeptonXLiteThemeModule),
    typeof(AbpAccountWebOpenIddictModule),
    typeof(AbpAspNetCoreSerilogModule),
    typeof(AbpSwashbuckleModule)
)]
public class MesHttpApiHostModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<OpenIddictBuilder>(builder =>
        {
            builder.AddValidation(options =>
            {
                options.AddAudiences("Mes");
                options.UseLocalServer();
                options.UseAspNetCore();
            });
        });
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var configuration = context.Services.GetConfiguration();
        var hostingEnvironment = context.Services.GetHostingEnvironment();

        ConfigureAuthentication(context);
        ConfigureBundles();
        ConfigureUrls(configuration);
        ConfigureConventionalControllers();
        ConfigureJsonEnumSerialization();
        ConfigureResponseWrapper(context);
        ConfigureExceptionStatusCodeMapping();
        ConfigureVirtualFileSystem(context);
        ConfigureCors(context, configuration);
        ConfigureSwaggerServices(context, configuration);
    }

    private void ConfigureAuthentication(ServiceConfigurationContext context)
    {
        context.Services.ForwardIdentityAuthenticationForBearer(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        ConfigureApiFriendlyCookieRedirects(context);
        context.Services.Configure<AbpClaimsPrincipalFactoryOptions>(options =>
        {
            options.IsDynamicClaimsEnabled = true;
        });
    }

    /// <summary>
    /// API规范.md §5.2：/api 下的未认证请求必须返回 401，不做页面重定向。
    /// Cookie 认证的默认行为是 302 → /Account/Login，只适用于 MVC 页面；
    /// 这里仅改写 /api 路径的挑战/拒绝结果，Swagger UI、登录页等非 /api 路径保持原有 302 跳转不变。
    /// </summary>
    private static void ConfigureApiFriendlyCookieRedirects(ServiceConfigurationContext context)
    {
        context.Services.PostConfigure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme, options =>
        {
            var defaultRedirectToLogin = options.Events.OnRedirectToLogin;
            var defaultRedirectToAccessDenied = options.Events.OnRedirectToAccessDenied;

            options.Events.OnRedirectToLogin = redirectContext =>
            {
                if (IsApiRequest(redirectContext.Request))
                {
                    redirectContext.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                }

                return defaultRedirectToLogin(redirectContext);
            };

            options.Events.OnRedirectToAccessDenied = redirectContext =>
            {
                if (IsApiRequest(redirectContext.Request))
                {
                    redirectContext.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                }

                return defaultRedirectToAccessDenied(redirectContext);
            };
        });
    }

    /// <summary>判断是否为 API 请求（/api 及其子路径，大小写不敏感）。</summary>
    private static bool IsApiRequest(HttpRequest request)
    {
        return request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase);
    }

    private void ConfigureBundles()
    {
        Configure<AbpBundlingOptions>(options =>
        {
            options.StyleBundles.Configure(
                LeptonXLiteThemeBundles.Styles.Global,
                bundle =>
                {
                    bundle.AddFiles("/global-styles.css");
                }
            );
        });
    }

    private void ConfigureUrls(IConfiguration configuration)
    {
        Configure<AppUrlOptions>(options =>
        {
            options.Applications["MVC"].RootUrl = configuration["App:SelfUrl"];
            options.RedirectAllowedUrls.AddRange(configuration["App:RedirectAllowedUrls"]?.Split(',') ?? Array.Empty<string>());

            options.Applications["Angular"].RootUrl = configuration["App:ClientUrl"];
            options.Applications["Angular"].Urls[AccountUrlNames.PasswordReset] = "account/reset-password";
        });
    }

    private void ConfigureVirtualFileSystem(ServiceConfigurationContext context)
    {
        var hostingEnvironment = context.Services.GetHostingEnvironment();

        if (hostingEnvironment.IsDevelopment())
        {
            // 源码目录解析：ContentRootPath 可能是 src\Mes.HttpApi.Host（dotnet run），
            // 也可能是 bin\Debug\net10.0（直接运行 dll），后者用 "..\Mes.Domain.Shared" 会得到不存在的目录，
            // 进而使 PhysicalFileProvider 构造抛 DirectoryNotFoundException，最终表现为 AbpInitializationException。
            var projectRoot = ResolveProjectRoot(hostingEnvironment.ContentRootPath);

            if (projectRoot == null)
            {
                return;
            }

            Configure<AbpVirtualFileSystemOptions>(options =>
            {
                options.FileSets.ReplaceEmbeddedByPhysical<MesDomainSharedModule>(
                    Path.Combine(projectRoot, "Mes.Domain.Shared"));
                options.FileSets.ReplaceEmbeddedByPhysical<MesDomainModule>(
                    Path.Combine(projectRoot, "Mes.Domain"));
                options.FileSets.ReplaceEmbeddedByPhysical<MesApplicationContractsModule>(
                    Path.Combine(projectRoot, "Mes.Application.Contracts"));
                options.FileSets.ReplaceEmbeddedByPhysical<MesApplicationModule>(
                    Path.Combine(projectRoot, "Mes.Application"));
            });
        }
    }

    /// <summary>
    /// 从 ContentRootPath 向上查找同时包含四个模块源码目录的 src 目录。
    /// 找不到时返回 null，调用方跳过物理文件替换（回退到嵌入资源，功能不受影响）。
    /// </summary>
    private static string? ResolveProjectRoot(string contentRootPath)
    {
        var required = new[] { "Mes.Domain.Shared", "Mes.Domain", "Mes.Application.Contracts", "Mes.Application" };
        var current = new DirectoryInfo(contentRootPath);

        while (current != null)
        {
            var candidate = current.FullName;
            if (required.All(name => Directory.Exists(Path.Combine(candidate, name))))
            {
                return candidate;
            }

            current = current.Parent;
        }

        return null;
    }

    private void ConfigureConventionalControllers()
    {
        Configure<AbpAspNetCoreMvcOptions>(options =>
        {
            options.ConventionalControllers.Create(
                typeof(MesApplicationModule).Assembly,
                setting =>
                {
                    // API规范.md §1.1 / §8.1：实体段统一为小写连字符复数（/api/app/materials、/api/app/process-routes）。
                    setting.UrlControllerNameNormalizer = MesUrlControllerNameNormalizer.Normalize;
                });
        });
    }

    /// <summary>
    /// API规范.md §8.1 D16：API 枚举统一序列化为名称字符串。
    /// 配置到 MVC JsonOptions 的 JsonSerializerOptions，是宿主内唯一的 JSON 配置入口：
    /// 输出侧（响应体）返回枚举名，如 category 返回 "RawMaterial" 而非 0；
    /// 输入侧（请求体）由 <see cref="Mes.Json.MesStringEnumConverter"/> 同时接受枚举名与已定义的整数序号，
    /// 未定义值（如 99）直接拒绝为 400，保持向后兼容的同时不放过非法值。
    /// Swagger 生成的枚举 schema 也会随之显示名称列表。
    /// </summary>
    private void ConfigureJsonEnumSerialization()
    {
        Configure<JsonOptions>(options =>
        {
            var serializerOptions = options.JsonSerializerOptions;

            if (serializerOptions.Converters.Any(converter => converter is Mes.Json.MesStringEnumConverter))
            {
                return;
            }

            serializerOptions.Converters.Add(new Mes.Json.MesStringEnumConverter());
        });
    }

    private void ConfigureResponseWrapper(ServiceConfigurationContext context)
    {
        Configure<MvcOptions>(options =>
        {
            // API规范.md §2：所有接口统一返回 {success, data, errors}，列表补齐 page / pageSize。
            options.Filters.Add<MesResponseWrapperFilter>();
        });
    }

    private void ConfigureExceptionStatusCodeMapping()
    {
        // API规范.md §5.2 / §5.3：业务错误码 → HTTP 状态码映射。
        // ABP 对未登记的业务错误码默认返回 403，因此 M1 涉及的全部错误码在此逐条显式登记。
        var mappings = new Dictionary<string, HttpStatusCode>
        {
            // 404 资源不存在
            [MesDomainErrorCodes.Material.NotFound] = HttpStatusCode.NotFound,
            [MesDomainErrorCodes.Warehouse.NotFound] = HttpStatusCode.NotFound,
            [MesDomainErrorCodes.Workshop.NotFound] = HttpStatusCode.NotFound,
            [MesDomainErrorCodes.ProductionLine.NotFound] = HttpStatusCode.NotFound,
            [MesDomainErrorCodes.ProcessRoute.NotFound] = HttpStatusCode.NotFound,
            [MesDomainErrorCodes.ProcessStep.NotFound] = HttpStatusCode.NotFound,

            // 409 状态冲突 / 唯一约束 / 引用冲突
            [MesDomainErrorCodes.Material.CodeDuplicated] = HttpStatusCode.Conflict,
            [MesDomainErrorCodes.Material.InUse] = HttpStatusCode.Conflict,
            [MesDomainErrorCodes.Warehouse.CodeDuplicated] = HttpStatusCode.Conflict,
            [MesDomainErrorCodes.Warehouse.InUse] = HttpStatusCode.Conflict,
            [MesDomainErrorCodes.Workshop.NameDuplicated] = HttpStatusCode.Conflict,
            [MesDomainErrorCodes.Workshop.InUse] = HttpStatusCode.Conflict,
            [MesDomainErrorCodes.ProductionLine.NameDuplicated] = HttpStatusCode.Conflict,
            [MesDomainErrorCodes.ProcessRoute.NameDuplicated] = HttpStatusCode.Conflict,

            // 400 参数校验 / 业务前置条件不满足
            [MesDomainErrorCodes.Material.CodeRequired] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.Material.CodeTooLong] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.Material.NameRequired] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.Material.SpecTooLong] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.Material.UnitRequired] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.Material.SafetyStockNegative] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.Material.DefaultWarehouseNotFound] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.Warehouse.CodeRequired] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.Warehouse.NameRequired] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.Warehouse.ParentSelfReference] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.Warehouse.ParentNotFound] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.Warehouse.ParentCircularReference] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.Workshop.NameRequired] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.ProductionLine.NameRequired] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.ProductionLine.WorkshopRequired] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.ProductionLine.WorkshopNotFound] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.ProcessRoute.ProductMaterialRequired] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.ProcessRoute.ProductMaterialNotFound] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.ProcessRoute.NameRequired] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.ProcessStep.SequenceDuplicated] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.ProcessStep.SequenceInvalid] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.ProcessStep.StepNameRequired] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.ProcessStep.StandardHoursNegative] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.Bom.CircularReference] = HttpStatusCode.BadRequest,
            // M3 工单（API规范.md §5.3，M3-S4 补录）
            // 404 资源不存在
            [MesDomainErrorCodes.WorkOrder.NotFound] = HttpStatusCode.NotFound,
            // 409 单号冲突 / 状态冲突 / 锁定版本失效
            [MesDomainErrorCodes.WorkOrder.OrderNoDuplicated] = HttpStatusCode.Conflict,
            [MesDomainErrorCodes.WorkOrder.OrderNoImmutable] = HttpStatusCode.Conflict,
            [MesDomainErrorCodes.WorkOrder.InvalidStateTransition] = HttpStatusCode.Conflict,
            [MesDomainErrorCodes.WorkOrder.BomVersionObsolete] = HttpStatusCode.Conflict,
            // 400 参数校验 / 业务前置条件不满足
            [MesDomainErrorCodes.WorkOrder.OrderNoRequired] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.WorkOrder.OrderNoTooLong] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.WorkOrder.ProductMaterialRequired] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.WorkOrder.InvalidPlannedQty] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.WorkOrder.InvalidPlannedDateRange] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.WorkOrder.InvalidReportQty] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.WorkOrder.MaterialNotFound] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.WorkOrder.MaterialLineNotFound] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.WorkOrder.MaterialDuplicated] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.WorkOrder.IssueQtyInvalid] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.WorkOrder.IssueItemsRequired] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.WorkOrder.StepNotReported] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.WorkOrder.OutputBelowThreshold] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.WorkOrder.MaterialNotIssued] = HttpStatusCode.BadRequest,

            // M4 库存（API规范.md §5.3 / §8.4，M4-S4 补录）
            // 404 资源不存在
            [MesDomainErrorCodes.Inventory.LedgerNotFound] = HttpStatusCode.NotFound,
            [MesDomainErrorCodes.Inventory.OriginalTransactionMissing] = HttpStatusCode.NotFound,
            // 409 库存不足 / 并发冲突 / 台账为负 / 红冲被拒
            [MesDomainErrorCodes.Inventory.InsufficientStock] = HttpStatusCode.Conflict,
            [MesDomainErrorCodes.Inventory.ConcurrencyConflict] = HttpStatusCode.Conflict,
            [MesDomainErrorCodes.Inventory.NegativeOnHand] = HttpStatusCode.Conflict,
            [MesDomainErrorCodes.Inventory.ReversalNotAllowed] = HttpStatusCode.Conflict,
            // 400 数量非法（盘点无差额不抛异常，不进本表：返回 200 + message 提示）
            [MesDomainErrorCodes.Inventory.InvalidQty] = HttpStatusCode.BadRequest,
            [MesDomainErrorCodes.Inventory.InvalidAdjustQty] = HttpStatusCode.BadRequest,

            [MesDomainErrorCodes.Querying.InvalidSorting] = HttpStatusCode.BadRequest,

            // M1 物料乐观锁并发冲突（R5 6.4）
            [MesDomainErrorCodes.Material.ConcurrencyConflict] = HttpStatusCode.Conflict
        };

        Configure<AbpExceptionHttpStatusCodeOptions>(options =>
        {
            foreach (var mapping in mappings)
            {
                options.ErrorCodeToHttpStatusCodeMappings[mapping.Key] = mapping.Value;
            }
        });
    }

    private static readonly Dictionary<string, string> ModuleSwaggerPrefixes = new()
    {
        // 模块分组 → 路由前缀（API规范.md §1.1 / §7）
        ["m1-basic"] = "api/app",
        ["m2-bom"] = "api/bom",
        ["m3-workorder"] = "api/workorder",
        ["m4-inventory"] = "api/inventory"
    };

    // M4-S7 修复项：M4 端点（含 ABP 自动 API 与自定义控制器）实际路由均在 api/app 下，
    // 与 M1 共享前缀，无法靠前缀区分；改为按资源段归类，使 m4-inventory 文档可用。
    // R5 补齐项（2026-12-26）：m2-bom / m3-workorder 分组此前同样为 0 个路径，
    // 按同一修法显式登记其资源段，使四个模块文档均可用。
    private static readonly Dictionary<string, string[]> ModuleSwaggerResourceSegments = new()
    {
        ["m2-bom"] = new[]
        {
            "api/app/bom-headers"
        },
        ["m3-workorder"] = new[]
        {
            "api/app/work-orders"
        },
        ["m4-inventory"] = new[]
        {
            "api/app/inventories",
            "api/app/stock-transactions",
            "api/app/inbound-records",
            "api/app/outbound-records",
            "api/app/warehouse-locations"
        }
    };

    private static bool MatchesModuleResource(string docName, string relativePath)
        => ModuleSwaggerResourceSegments.TryGetValue(docName, out var segments)
           && segments.Any(segment => relativePath.StartsWith(segment, StringComparison.OrdinalIgnoreCase));

    private static bool MatchesAnyModuleResource(string relativePath)
        => ModuleSwaggerResourceSegments.Values.Any(segments =>
            segments.Any(segment => relativePath.StartsWith(segment, StringComparison.OrdinalIgnoreCase)));

    /// <summary>资源段已归属其他模块文档时返回 true，避免在共享前缀的模块文档中重复出现。</summary>
    private static bool IsResourceOwnedByOtherModule(string docName, string relativePath)
        => ModuleSwaggerResourceSegments.Any(pair =>
            !string.Equals(pair.Key, docName, StringComparison.OrdinalIgnoreCase)
            && pair.Value.Any(segment => relativePath.StartsWith(segment, StringComparison.OrdinalIgnoreCase)));

    private static void ConfigureSwaggerServices(ServiceConfigurationContext context, IConfiguration configuration)
    {
        context.Services.AddAbpSwaggerGenWithOAuth(
            configuration["AuthServer:Authority"]!,
            new Dictionary<string, string>
            {
                    {"Mes", "Mes API"}
            },
            options =>
            {
                // API规范.md §7：四个模块文档 + 默认文档（承载 Account / Identity 等框架接口）。
                options.SwaggerDoc("v1", new OpenApiInfo { Title = "Mes API", Version = "v1" });
                options.SwaggerDoc("m1-basic", new OpenApiInfo { Title = "M1 基础数据", Version = "v1" });
                options.SwaggerDoc("m2-bom", new OpenApiInfo { Title = "M2 BOM 管理", Version = "v1" });
                options.SwaggerDoc("m3-workorder", new OpenApiInfo { Title = "M3 生产工单", Version = "v1" });
                options.SwaggerDoc("m4-inventory", new OpenApiInfo { Title = "M4 库存管理", Version = "v1" });
                options.DocInclusionPredicate(ShouldIncludeInDoc);
                options.CustomSchemaIds(type => type.FullName);
            });
    }

    private static bool ShouldIncludeInDoc(string docName, ApiDescription description)
    {
        var relativePath = description.RelativePath?.TrimStart('/');

        if (string.IsNullOrEmpty(relativePath))
        {
            return docName == "v1";
        }

        if (docName == "v1")
        {
            return !MatchesAnyModuleResource(relativePath)
                   && !ModuleSwaggerPrefixes.Values.Any(prefix =>
                       relativePath.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase));
        }

        if (MatchesModuleResource(docName, relativePath))
        {
            return true;
        }

        if (ModuleSwaggerPrefixes.TryGetValue(docName, out var modulePrefix)
            && relativePath.StartsWith(modulePrefix + "/", StringComparison.OrdinalIgnoreCase))
        {
            return !IsResourceOwnedByOtherModule(docName, relativePath);
        }

        return false;
    }

    private void ConfigureCors(ServiceConfigurationContext context, IConfiguration configuration)
    {
        context.Services.AddCors(options =>
        {
            options.AddDefaultPolicy(builder =>
            {
                builder
                    .WithOrigins(configuration["App:CorsOrigins"]?
                        .Split(",", StringSplitOptions.RemoveEmptyEntries)
                        .Select(o => o.RemovePostFix("/"))
                        .ToArray() ?? Array.Empty<string>())
                    .WithAbpExposedHeaders()
                    .SetIsOriginAllowedToAllowWildcardSubdomains()
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            });
        });
    }

    public override void OnApplicationInitialization(ApplicationInitializationContext context)
    {
        var app = context.GetApplicationBuilder();
        var env = context.GetEnvironment();

        if (env.IsDevelopment())
        {
            app.UseDeveloperExceptionPage();
        }

        app.UseAbpRequestLocalization();

        if (!env.IsDevelopment())
        {
            app.UseErrorPage();
        }

        app.UseCorrelationId();
        app.UseMiddleware<MesStatusCodeBodyMiddleware>();
        app.MapAbpStaticAssets();
        app.UseRouting();
        app.UseCors();
        app.UseAuthentication();
        app.UseAbpOpenIddictValidation();

        if (MultiTenancyConsts.IsEnabled)
        {
            app.UseMultiTenancy();
        }
        app.UseUnitOfWork();
        app.UseDynamicClaims();
        app.UseAuthorization();

        var configuration = context.ServiceProvider.GetRequiredService<IConfiguration>();

        // API规范.md §7：仅开发环境开启 Swagger；生产环境通过 Swagger:Enabled=true/false 显式控制。
        if (configuration.GetValue("Swagger:Enabled", env.IsDevelopment()))
        {
            app.UseSwagger();
            app.UseAbpSwaggerUI(c =>
            {
                c.SwaggerEndpoint("/swagger/v1/swagger.json", "Mes API");
                c.SwaggerEndpoint("/swagger/m1-basic/swagger.json", "M1 基础数据");
                c.SwaggerEndpoint("/swagger/m2-bom/swagger.json", "M2 BOM 管理");
                c.SwaggerEndpoint("/swagger/m3-workorder/swagger.json", "M3 生产工单");
                c.SwaggerEndpoint("/swagger/m4-inventory/swagger.json", "M4 库存管理");

                c.OAuthClientId(configuration["AuthServer:SwaggerClientId"]);
                c.OAuthScopes("Mes");
            });
        }

        app.UseAuditing();
        app.UseAbpSerilogEnrichers();
        app.UseConfiguredEndpoints();
    }
}
