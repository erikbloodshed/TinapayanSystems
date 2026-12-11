using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261210020908_AddDiscountTaxAndOrderLocation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_vat_registered",
            table: "suppliers",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<decimal>(
            name: "tax_rate",
            table: "stores_settings",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<int>(
            name: "location_id",
            table: "purchase_orders",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "supplier_reference",
            table: "purchase_orders",
            type: "character varying(50)",
            maxLength: 50,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<decimal>(
            name: "tax_rate",
            table: "purchase_orders",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<decimal>(
            name: "discount",
            table: "purchase_order_lines",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<bool>(
            name: "is_discount_percent",
            table: "purchase_order_lines",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_taxable",
            table: "purchase_order_lines",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddCheckConstraint(
            name: "CK_StoresSettings_TaxRate",
            table: "stores_settings",
            sql: "tax_rate BETWEEN 0 AND 100");

        migrationBuilder.CreateIndex(
            name: "ix_purchase_orders_location_id",
            table: "purchase_orders",
            column: "location_id");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PurchaseOrders_TaxRate",
            table: "purchase_orders",
            sql: "tax_rate BETWEEN 0 AND 100");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PurchaseOrderLines_Discount",
            table: "purchase_order_lines",
            sql: "discount >= 0 AND (CASE WHEN is_discount_percent THEN discount <= 100 ELSE discount <= unit_price END)");

        migrationBuilder.AddForeignKey(
            name: "fk_purchase_orders_locations_location_id",
            table: "purchase_orders",
            column: "location_id",
            principalTable: "locations",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_purchase_orders_locations_location_id",
            table: "purchase_orders");

        migrationBuilder.DropCheckConstraint(
            name: "CK_StoresSettings_TaxRate",
            table: "stores_settings");

        migrationBuilder.DropIndex(
            name: "ix_purchase_orders_location_id",
            table: "purchase_orders");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PurchaseOrders_TaxRate",
            table: "purchase_orders");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PurchaseOrderLines_Discount",
            table: "purchase_order_lines");

        migrationBuilder.DropColumn(
            name: "is_vat_registered",
            table: "suppliers");

        migrationBuilder.DropColumn(
            name: "tax_rate",
            table: "stores_settings");

        migrationBuilder.DropColumn(
            name: "location_id",
            table: "purchase_orders");

        migrationBuilder.DropColumn(
            name: "supplier_reference",
            table: "purchase_orders");

        migrationBuilder.DropColumn(
            name: "tax_rate",
            table: "purchase_orders");

        migrationBuilder.DropColumn(
            name: "discount",
            table: "purchase_order_lines");

        migrationBuilder.DropColumn(
            name: "is_discount_percent",
            table: "purchase_order_lines");

        migrationBuilder.DropColumn(
            name: "is_taxable",
            table: "purchase_order_lines");
    }
}
