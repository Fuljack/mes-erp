using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mes.Migrations
{
    /// <inheritdoc />
    public partial class Add_WorkOrder_Tables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "app_document_sequences",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    doc_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    prefix = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    date_format = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "yyyyMMdd"),
                    current_no = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    reset_cycle = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Daily"),
                    last_reset_date = table.Column<DateTime>(type: "date", nullable: true),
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
                    table.PrimaryKey("pk_app_document_sequences", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "app_work_orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_no = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    product_material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bom_header_id = table.Column<Guid>(type: "uuid", nullable: false),
                    route_id = table.Column<Guid>(type: "uuid", nullable: true),
                    planned_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    planned_start_date = table.Column<DateTime>(type: "date", nullable: false),
                    planned_end_date = table.Column<DateTime>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Created"),
                    assigned_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actual_hours = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m),
                    actual_output = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m),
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
                    table.PrimaryKey("pk_app_work_orders", x => x.id);
                    table.ForeignKey(
                        name: "FK_app_work_orders_app_bom_headers_bom_header_id",
                        column: x => x.bom_header_id,
                        principalTable: "app_bom_headers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_app_work_orders_app_materials_product_material_id",
                        column: x => x.product_material_id,
                        principalTable: "app_materials",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_app_work_orders_app_process_routes_route_id",
                        column: x => x.route_id,
                        principalTable: "app_process_routes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_app_work_orders_app_production_lines_assigned_line_id",
                        column: x => x.assigned_line_id,
                        principalTable: "app_production_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "app_work_order_materials",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    work_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bom_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    required_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    issued_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m),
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
                    table.PrimaryKey("pk_app_work_order_materials", x => x.id);
                    table.ForeignKey(
                        name: "FK_app_work_order_materials_app_bom_lines_bom_line_id",
                        column: x => x.bom_line_id,
                        principalTable: "app_bom_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_app_work_order_materials_app_materials_material_id",
                        column: x => x.material_id,
                        principalTable: "app_materials",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_app_work_order_materials_app_work_orders_work_order_id",
                        column: x => x.work_order_id,
                        principalTable: "app_work_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "app_work_order_reports",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    work_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    step_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actual_hours = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m),
                    qualified_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m),
                    defective_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m),
                    scrap_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m),
                    report_time = table.Column<DateTime>(type: "timestamptz", nullable: false, defaultValueSql: "now()"),
                    reporter_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_app_work_order_reports", x => x.id);
                    table.ForeignKey(
                        name: "FK_app_work_order_reports_app_process_steps_step_id",
                        column: x => x.step_id,
                        principalTable: "app_process_steps",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_app_work_order_reports_app_work_orders_work_order_id",
                        column: x => x.work_order_id,
                        principalTable: "app_work_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_app_work_order_materials_bom_line_id",
                table: "app_work_order_materials",
                column: "bom_line_id");

            migrationBuilder.CreateIndex(
                name: "IX_app_work_order_materials_work_order_id",
                table: "app_work_order_materials",
                column: "work_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_wo_materials_material",
                table: "app_work_order_materials",
                column: "material_id");

            migrationBuilder.CreateIndex(
                name: "IX_app_work_order_reports_step_id",
                table: "app_work_order_reports",
                column: "step_id");

            migrationBuilder.CreateIndex(
                name: "ix_wo_reports_order_time",
                table: "app_work_order_reports",
                columns: new[] { "work_order_id", "report_time" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_app_work_orders_bom_header_id",
                table: "app_work_orders",
                column: "bom_header_id");

            migrationBuilder.CreateIndex(
                name: "IX_app_work_orders_product_material_id",
                table: "app_work_orders",
                column: "product_material_id");

            migrationBuilder.CreateIndex(
                name: "IX_app_work_orders_route_id",
                table: "app_work_orders",
                column: "route_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_line",
                table: "app_work_orders",
                column: "assigned_line_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_orders_tenant_status_date",
                table: "app_work_orders",
                columns: new[] { "tenant_id", "status", "planned_start_date" },
                descending: new[] { false, false, true });

            // D-M3-8：三个唯一索引需 COALESCE 兜底（宿主租户 tenant_id 为 NULL）与软删除过滤，
            // EF Core 无法用 HasIndex 表达这类部分索引，改为手写 SQL 建立。
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX uk_work_orders_tenant_order_no ON app_work_orders " +
                "(COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid), order_no) " +
                "WHERE is_deleted = false;");

            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX uk_wo_materials_order_material ON app_work_order_materials " +
                "(work_order_id, material_id) WHERE is_deleted = false;");

            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX uk_doc_seq_tenant_type ON app_document_sequences " +
                "(COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid), doc_type) " +
                "WHERE is_deleted = false;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // 先删手写索引再删表，保证 Down() 可在任意状态下重复执行
            migrationBuilder.Sql("DROP INDEX IF EXISTS uk_work_orders_tenant_order_no;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS uk_wo_materials_order_material;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS uk_doc_seq_tenant_type;");

            migrationBuilder.DropTable(
                name: "app_document_sequences");

            migrationBuilder.DropTable(
                name: "app_work_order_materials");

            migrationBuilder.DropTable(
                name: "app_work_order_reports");

            migrationBuilder.DropTable(
                name: "app_work_orders");
        }
    }
}
