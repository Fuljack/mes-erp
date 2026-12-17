using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mes.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantNullSafeUniqueIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uk_workshops_tenant_name",
                table: "app_workshops");

            migrationBuilder.DropIndex(
                name: "uk_warehouses_tenant_code",
                table: "app_warehouses");

            migrationBuilder.DropIndex(
                name: "uk_lines_tenant_workshop_name",
                table: "app_production_lines");

            migrationBuilder.DropIndex(
                name: "uk_routes_tenant_name",
                table: "app_process_routes");

            migrationBuilder.DropIndex(
                name: "uk_materials_tenant_code",
                table: "app_materials");

            // 重建为 COALESCE 表达式唯一索引。
            // PostgreSQL 中 NULL 互不相等，(tenant_id, code) 普通唯一索引在 tenant_id 为 NULL 时
            // 完全失效，宿主(未启用多租户)写入会绕过防重。用零 GUID 兜底把 NULL 归一到同一值，
            // 唯一约束才对所有租户空间（含 NULL）生效。软删除记录仍由 is_deleted = false 排除。
            migrationBuilder.Sql(@"CREATE UNIQUE INDEX uk_workshops_tenant_name
    ON app_workshops (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid), name)
    WHERE is_deleted = false;");

            migrationBuilder.Sql(@"CREATE UNIQUE INDEX uk_warehouses_tenant_code
    ON app_warehouses (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid), code)
    WHERE is_deleted = false;");

            migrationBuilder.Sql(@"CREATE UNIQUE INDEX uk_lines_tenant_workshop_name
    ON app_production_lines (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid), workshop_id, name)
    WHERE is_deleted = false;");

            migrationBuilder.Sql(@"CREATE UNIQUE INDEX uk_routes_tenant_name
    ON app_process_routes (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid), name)
    WHERE is_deleted = false;");

            migrationBuilder.Sql(@"CREATE UNIQUE INDEX uk_materials_tenant_code
    ON app_materials (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid), code)
    WHERE is_deleted = false;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // 先移除 Up 中创建的表达式索引，再按 EF 快照还原普通唯一索引。
            migrationBuilder.Sql("DROP INDEX IF EXISTS uk_workshops_tenant_name;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS uk_warehouses_tenant_code;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS uk_lines_tenant_workshop_name;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS uk_routes_tenant_name;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS uk_materials_tenant_code;");

            migrationBuilder.CreateIndex(
                name: "uk_workshops_tenant_name",
                table: "app_workshops",
                columns: new[] { "tenant_id", "name" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "uk_warehouses_tenant_code",
                table: "app_warehouses",
                columns: new[] { "tenant_id", "code" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "uk_lines_tenant_workshop_name",
                table: "app_production_lines",
                columns: new[] { "tenant_id", "workshop_id", "name" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "uk_routes_tenant_name",
                table: "app_process_routes",
                columns: new[] { "tenant_id", "name" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "uk_materials_tenant_code",
                table: "app_materials",
                columns: new[] { "tenant_id", "code" },
                unique: true,
                filter: "is_deleted = false");
        }
    }
}
