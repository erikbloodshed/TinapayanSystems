using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261219010604_AllowNegativeStock : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_StockLevels_Quantity",
            table: "stock_levels");

        migrationBuilder.AddColumn<bool>(
            name: "allows_negative_stock",
            table: "stores_settings",
            type: "boolean",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "allows_negative_stock",
            table: "stores_settings");

        migrationBuilder.AddCheckConstraint(
            name: "CK_StockLevels_Quantity",
            table: "stock_levels",
            sql: "quantity >= 0");
    }
}
