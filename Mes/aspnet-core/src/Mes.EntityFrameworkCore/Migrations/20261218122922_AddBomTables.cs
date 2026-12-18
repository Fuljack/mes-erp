using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mes.Migrations
{
    /// <inheritdoc />
    public partial class AddBomTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "app_bom_headers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_no = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    effective_date = table.Column<DateTime>(type: "date", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Draft"),
                    extra_properties = table.Column<string>(type: "text", nullable: false),
                    concurrency_stamp = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    creation_time = table.Column<DateTime>(type: "timestamptz", nullable: false, defaultValueSql: "now()"),
                    creator_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_modification_time = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    last_modifier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    deleter_id = table.Column<Guid>(type: "uuid", nullable: true),
                    deletion_time = table.Column<DateTime>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_app_bom_headers", x => x.id);
                    table.ForeignKey(
                        name: "FK_app_bom_headers_app_materials_product_material_id",
                        column: x => x.product_material_id,
                        principalTable: "app_materials",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "app_bom_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    header_id = table.Column<Guid>(type: "uuid", nullable: false),
                    child_material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    loss_rate = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: false, defaultValue: 0m),
                    bom_level = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    creation_time = table.Column<DateTime>(type: "timestamptz", nullable: false, defaultValueSql: "now()"),
                    creator_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_modification_time = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    last_modifier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    deleter_id = table.Column<Guid>(type: "uuid", nullable: true),
                    deletion_time = table.Column<DateTime>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_app_bom_lines", x => x.id);
                    table.ForeignKey(
                        name: "FK_app_bom_lines_app_bom_headers_header_id",
                        column: x => x.header_id,
                        principalTable: "app_bom_headers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_app_bom_lines_app_materials_child_material_id",
                        column: x => x.child_material_id,
                        principalTable: "app_materials",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_bom_headers_effective",
                table: "app_bom_headers",
                column: "effective_date");

            migrationBuilder.CreateIndex(
                name: "ix_bom_headers_product_status",
                table: "app_bom_headers",
                columns: new[] { "product_material_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_bom_lines_child",
                table: "app_bom_lines",
                column: "child_material_id");

            migrationBuilder.CreateIndex(
                name: "ix_bom_lines_header",
                table: "app_bom_lines",
                columns: new[] { "header_id", "bom_level" });

            // 版本唯一与生效版本唯一均为 COALESCE 表达式部分唯一索引。
            // PostgreSQL 中 NULL 互不相等，(tenant_id, ...) 普通唯一索引在 tenant_id 为 NULL
            // 时完全失效，宿主(未启用多租户)写入会绕过防重。用零 GUID 兜底把 NULL 归一到同一值，
            // 唯一约束才对所有租户空间（含 NULL）生效。软删除记录由 is_deleted = false 排除。
            // 写法与 M1 的 AddTenantNullSafeUniqueIndexes 保持一致。
            migrationBuilder.Sql(@"CREATE UNIQUE INDEX uk_bom_headers_tenant_product_version
    ON app_bom_headers (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid), product_material_id, version_no)
    WHERE is_deleted = false;");

            // D-M2-3 裁定（2026-12-18）：同一租户、同一产品最多一条 Approved。
            migrationBuilder.Sql(@"CREATE UNIQUE INDEX uk_bom_headers_product_approved
    ON app_bom_headers (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid), product_material_id)
    WHERE status = 'Approved' AND is_deleted = false;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uk_bom_headers_product_approved",
                table: "app_bom_headers");

            migrationBuilder.DropIndex(
                name: "uk_bom_headers_tenant_product_version",
                table: "app_bom_headers");

            migrationBuilder.DropTable(
                name: "app_bom_lines");

            migrationBuilder.DropTable(
                name: "app_bom_headers");
        }
    }
}
