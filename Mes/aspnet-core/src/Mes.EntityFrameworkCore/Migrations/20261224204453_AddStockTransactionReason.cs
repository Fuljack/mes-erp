using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mes.Migrations
{
    /// <inheritdoc />
    public partial class AddStockTransactionReason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "reason",
                table: "app_stock_transactions",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "reason",
                table: "app_stock_transactions");
        }
    }
}
