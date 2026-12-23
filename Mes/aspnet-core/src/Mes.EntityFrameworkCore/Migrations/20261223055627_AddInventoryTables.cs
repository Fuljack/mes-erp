using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mes.Migrations
{
    /// <summary>
    /// M4 库存五表（数据库设计.md §4.14 / §5.1）。
    /// 相对 EF 自动生成结果的落地改动：
    /// 1) 移除 app_inventory_ledgers.xmin 列声明——xmin 是 PostgreSQL 系统列，不能出现在 CREATE TABLE 中；
    ///    EF 侧以影子属性映射为并发令牌（D-M4-3），数据库使用系统列本身。
    /// 2) 移除 9 条 EF 自动生成的外键单列索引（IX_&lt;表&gt;_&lt;列&gt;），索引口径固定为 §5.1 的 11 条业务索引。
    /// 3) 追加 2 条 COALESCE 表达式部分唯一索引的原生 SQL（EF Core 无法声明表达式索引）。
    /// </summary>
    public partial class AddInventoryTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "app_inbound_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    source_doc_no = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    batch_no = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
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
                    table.PrimaryKey("pk_app_inbound_records", x => x.id);
                    table.CheckConstraint("chk_inbound_qty_positive", "qty > 0");
                    table.ForeignKey(
                        name: "FK_app_inbound_records_app_materials_material_id",
                        column: x => x.material_id,
                        principalTable: "app_materials",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_app_inbound_records_app_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalTable: "app_warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "app_inventory_ledgers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    on_hand_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m),
                    reserved_qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m),
                    last_updated_time = table.Column<DateTime>(type: "timestamptz", nullable: true),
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
                    table.PrimaryKey("pk_app_inventory_ledgers", x => x.id);
                    table.CheckConstraint("chk_ledger_onhand_nonneg", "on_hand_qty >= 0");
                    table.ForeignKey(
                        name: "FK_app_inventory_ledgers_app_materials_material_id",
                        column: x => x.material_id,
                        principalTable: "app_materials",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_app_inventory_ledgers_app_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalTable: "app_warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "app_outbound_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    target_doc_no = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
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
                    table.PrimaryKey("pk_app_outbound_records", x => x.id);
                    table.CheckConstraint("chk_outbound_qty_positive", "qty > 0");
                    table.ForeignKey(
                        name: "FK_app_outbound_records_app_materials_material_id",
                        column: x => x.material_id,
                        principalTable: "app_materials",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_app_outbound_records_app_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalTable: "app_warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "app_stock_transactions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    transaction_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    qty = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    reference_doc_no = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    original_transaction_id = table.Column<Guid>(type: "uuid", nullable: true),
                    create_time = table.Column<DateTime>(type: "timestamptz", nullable: false, defaultValueSql: "now()"),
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
                    table.PrimaryKey("pk_app_stock_transactions", x => x.id);
                    table.CheckConstraint("chk_stock_tx_qty_sign", "(transaction_type = 'Inbound' AND qty > 0) OR (transaction_type = 'Outbound' AND qty < 0) OR (transaction_type IN ('Adjustment', 'Reversal') AND qty <> 0)");
                    table.CheckConstraint("chk_stock_tx_reversal_ref", "(transaction_type = 'Reversal') = (original_transaction_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_app_stock_transactions_app_materials_material_id",
                        column: x => x.material_id,
                        principalTable: "app_materials",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_app_stock_transactions_app_stock_transactions_original_tran~",
                        column: x => x.original_transaction_id,
                        principalTable: "app_stock_transactions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_app_stock_transactions_app_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalTable: "app_warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "app_warehouse_locations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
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
                    table.PrimaryKey("pk_app_warehouse_locations", x => x.id);
                    table.ForeignKey(
                        name: "FK_app_warehouse_locations_app_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalTable: "app_warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });



            migrationBuilder.CreateIndex(
                name: "ix_inbound_material",
                table: "app_inbound_records",
                columns: new[] { "tenant_id", "material_id" });

            migrationBuilder.CreateIndex(
                name: "ix_inbound_source_doc",
                table: "app_inbound_records",
                columns: new[] { "tenant_id", "source_doc_no" });



            migrationBuilder.CreateIndex(
                name: "ix_ledgers_warehouse_qty",
                table: "app_inventory_ledgers",
                columns: new[] { "tenant_id", "warehouse_id", "on_hand_qty" });



            migrationBuilder.CreateIndex(
                name: "ix_outbound_material",
                table: "app_outbound_records",
                columns: new[] { "tenant_id", "material_id" });

            migrationBuilder.CreateIndex(
                name: "ix_outbound_target_doc",
                table: "app_outbound_records",
                columns: new[] { "tenant_id", "target_doc_no" });



            migrationBuilder.CreateIndex(
                name: "ix_transactions_material_time",
                table: "app_stock_transactions",
                columns: new[] { "tenant_id", "material_id", "create_time" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "ix_transactions_original",
                table: "app_stock_transactions",
                column: "original_transaction_id");

            migrationBuilder.CreateIndex(
                name: "ix_transactions_ref_doc",
                table: "app_stock_transactions",
                columns: new[] { "tenant_id", "reference_doc_no" });

            migrationBuilder.CreateIndex(
                name: "ix_transactions_type",
                table: "app_stock_transactions",
                columns: new[] { "tenant_id", "transaction_type", "create_time" },
                descending: new[] { false, false, true });

            // 数据库设计.md §5.1：EF Core 无法声明表达式索引，以下两条 COALESCE 表达式部分唯一索引以原生 SQL 创建
            // 写法与 app_materials 的 uk_materials_tenant_code 一致：NULL tenant_id 折叠为全零 GUID，软删除行不参与唯一性
            migrationBuilder.Sql(@"
CREATE UNIQUE INDEX uk_ledgers_tenant_material_warehouse
    ON app_inventory_ledgers (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid), material_id, warehouse_id)
    WHERE is_deleted = false;");

            migrationBuilder.Sql(@"
CREATE UNIQUE INDEX uk_locations_tenant_warehouse_code
    ON app_warehouse_locations (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid), warehouse_id, code)
    WHERE is_deleted = false;");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS uk_ledgers_tenant_material_warehouse;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS uk_locations_tenant_warehouse_code;");

            migrationBuilder.DropTable(
                name: "app_inbound_records");

            migrationBuilder.DropTable(
                name: "app_inventory_ledgers");

            migrationBuilder.DropTable(
                name: "app_outbound_records");

            migrationBuilder.DropTable(
                name: "app_stock_transactions");

            migrationBuilder.DropTable(
                name: "app_warehouse_locations");
        }
    }
}
