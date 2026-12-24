using System;
using System.Linq;
using System.Reflection;
using Mes.Conventions;
using Mes.Controllers;
using Mes.Inventories;
using Mes.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Mes.M4;

/// <summary>
/// M4-S4 接口层契约测试（API规范.md §8.4 冻结口径）。
/// 覆盖三件事：①库存台账 / 入库记录 / 出库记录走 ABP 自动 API，落在 <c>/api/app/{kebab 复数}</c>；
/// ②流水控制器显式承载 <c>GET /api/app/stock-transactions</c> 与 <c>POST /api/app/stock-transactions/adjust</c>；
/// ③写端点声明 <c>Mes.Inventories.Adjust</c> 权限点（T-API-02 越权 403 的声明层依据）。
/// 真实 HTTP 状态码（409 / 403）由 M4-S6 在 PostgreSQL 环境实测。
/// </summary>
public class M4HttpApiContractTests
{
    [Theory]
    [InlineData("Inventory", "inventories")]
    [InlineData("InboundRecord", "inbound-records")]
    [InlineData("OutboundRecord", "outbound-records")]
    [InlineData("StockTransaction", "stock-transactions")]
    public void Controller_Name_Should_Map_To_Plural_Kebab_Case(string controllerName, string expected)
    {
        MesUrlControllerNameNormalizer.ToPluralKebabCase(controllerName).ShouldBe(expected);
    }

    [Fact]
    public void Query_Services_Should_Keep_Conventional_Api_Enabled()
    {
        // 台账 / 入库记录 / 出库记录不写控制器，依赖 ABP 自动 API 暴露 /api/app/{kebab 复数}
        IsConventionalApiDisabled(typeof(InventoryAppService)).ShouldBeFalse();
        IsConventionalApiDisabled(typeof(InboundRecordAppService)).ShouldBeFalse();
        IsConventionalApiDisabled(typeof(OutboundRecordAppService)).ShouldBeFalse();

        // 流水服务关闭自动 API，改由 StockTransactionsController 承载，避免同一模板重复注册
        IsConventionalApiDisabled(typeof(StockTransactionAppService)).ShouldBeTrue();
    }

    [Fact]
    public void StockTransactionsController_Should_Declare_App_Area_Route_And_Swagger_Group()
    {
        var type = typeof(StockTransactionsController);

        type.GetCustomAttribute<AreaAttribute>()!.RouteValue.ShouldBe("app");
        type.GetCustomAttribute<RouteAttribute>()!.Template.ShouldBe("api/app/stock-transactions");
        type.GetCustomAttribute<ApiExplorerSettingsAttribute>()!.GroupName.ShouldBe("m4-inventory");
    }

    [Fact]
    public void StockTransactionsController_Endpoints_Should_Match_Frozen_Contract()
    {
        var listMethod = typeof(StockTransactionsController)
            .GetMethod(nameof(StockTransactionsController.GetListAsync))!;
        listMethod.GetCustomAttribute<HttpGetAttribute>().ShouldNotBeNull();
        listMethod.GetCustomAttribute<AuthorizeAttribute>()!.Policy
            .ShouldBe(MesPermissions.Inventories.Default);

        var adjustMethod = typeof(StockTransactionsController)
            .GetMethod(nameof(StockTransactionsController.AdjustAsync))!;
        adjustMethod.GetCustomAttribute<HttpPostAttribute>()!.Template.ShouldBe("adjust");
        adjustMethod.GetCustomAttribute<AuthorizeAttribute>()!.Policy
            .ShouldBe(MesPermissions.Inventories.Adjust);

        // 写端点权限点必须独立于读端点，否则越权 403 用例（T-API-02）无从成立
        MesPermissions.Inventories.Adjust.ShouldNotBe(MesPermissions.Inventories.Default);
    }

    [Fact]
    public void All_Controller_Endpoints_Should_Be_Authorized()
    {
        var endpoints = typeof(StockTransactionsController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttribute<HttpGetAttribute>() != null
                        || m.GetCustomAttribute<HttpPostAttribute>() != null)
            .ToList();

        endpoints.Count.ShouldBe(3);

        foreach (var endpoint in endpoints)
        {
            var policy = endpoint.GetCustomAttribute<AuthorizeAttribute>()?.Policy;
            policy.ShouldNotBeNullOrEmpty($"端点 {endpoint.Name} 缺少权限点声明");
            policy!.ShouldStartWith("Mes.Inventories");
        }
    }

    [Fact]
    public void Reversal_Endpoint_Should_Be_Post_Reversal_With_Adjust_Policy()
    {
        // M4-S6 补齐（回归 3.4.11）：差错以红冲新流水表达，端点 POST /api/app/stock-transactions/reversal
        var controller = typeof(StockTransactionsController);
        controller.GetCustomAttribute<RouteAttribute>()!.Template.ShouldBe("api/app/stock-transactions");

        var reverseMethod = controller.GetMethod(nameof(StockTransactionsController.ReverseAsync));
        reverseMethod.ShouldNotBeNull();

        var postAttribute = reverseMethod!.GetCustomAttribute<HttpPostAttribute>();
        postAttribute.ShouldNotBeNull();
        postAttribute!.Template.ShouldBe("reversal");

        // 红冲与盘点调整同属库存更正写操作，复用同一权限点，权限总数保持 21（D-M4-20）
        reverseMethod.GetCustomAttribute<AuthorizeAttribute>()!.Policy
            .ShouldBe(MesPermissions.Inventories.Adjust);

        // 入参只承载原流水 ID 与原因，「单据是否 Completed」由服务端判定，不接受前端传入
        var inputType = reverseMethod.GetParameters().Single().ParameterType;
        inputType.ShouldBe(typeof(StockReverseInput));
        inputType.GetProperty("SourceDocumentCompleted").ShouldBeNull();
    }

    [Fact]
    public void WarehouseLocation_Service_Should_Expose_Read_Only_Conventional_Api()
    {
        // D-M4-20：库位端点随 M4-S5 落地，由自动 API 暴露为 GET /api/app/warehouse-locations
        MesUrlControllerNameNormalizer.ToPluralKebabCase("WarehouseLocation").ShouldBe("warehouse-locations");

        var serviceType = typeof(WarehouseLocationAppService);
        IsConventionalApiDisabled(serviceType).ShouldBeFalse();

        // 权限复用 M1 仓库查询权限点（D-M4-10），不新增权限点
        serviceType.GetCustomAttribute<AuthorizeAttribute>()!.Policy
            .ShouldBe(MesPermissions.Warehouses.Default);

        // 只读：对外仅一个列表方法，不提供写端点
        var publicMethods = serviceType
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .ToList();
        publicMethods.Count.ShouldBe(1);
        publicMethods[0].Name.ShouldBe("GetListAsync");
        publicMethods[0].GetParameters().Single().ParameterType
            .ShouldBe(typeof(GetWarehouseLocationsInput));
    }

    private static bool IsConventionalApiDisabled(Type applicationServiceType)
    {
        var attribute = applicationServiceType.GetCustomAttribute<RemoteServiceAttribute>();
        return attribute is { IsEnabled: false };
    }
}