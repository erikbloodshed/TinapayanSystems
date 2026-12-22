using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261222083131_VatTypes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "vat_type",
            table: "supplier_items",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "prices_include_tax",
            table: "purchase_orders",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddCheckConstraint(
            name: "CK_PurchaseOrders_PricesIncludeTax",
            table: "purchase_orders",
            sql: "NOT prices_include_tax OR tax_rate > 0");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_PurchaseOrders_PricesIncludeTax",
            table: "purchase_orders");

        migrationBuilder.DropColumn(
            name: "vat_type",
            table: "supplier_items");

        migrationBuilder.DropColumn(
            name: "prices_include_tax",
            table: "purchase_orders");
    }
}
