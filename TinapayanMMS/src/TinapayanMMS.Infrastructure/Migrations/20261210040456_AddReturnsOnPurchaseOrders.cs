using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261210040456_AddReturnsOnPurchaseOrders : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "purchase_order_id",
            table: "supplier_returns",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "receipt_line_id",
            table: "supplier_return_lines",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "returned_standard_quantity",
            table: "purchase_order_lines",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.CreateIndex(
            name: "ix_supplier_returns_purchase_order_id",
            table: "supplier_returns",
            column: "purchase_order_id");

        migrationBuilder.CreateIndex(
            name: "ix_supplier_return_lines_receipt_line_id",
            table: "supplier_return_lines",
            column: "receipt_line_id");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PurchaseOrderLines_Returned",
            table: "purchase_order_lines",
            sql: "returned_standard_quantity >= 0 AND returned_standard_quantity <= received_standard_quantity");

        migrationBuilder.AddForeignKey(
            name: "fk_supplier_return_lines_receipt_lines_receipt_line_id",
            table: "supplier_return_lines",
            column: "receipt_line_id",
            principalTable: "receipt_lines",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_supplier_returns_purchase_orders_purchase_order_id",
            table: "supplier_returns",
            column: "purchase_order_id",
            principalTable: "purchase_orders",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_supplier_return_lines_receipt_lines_receipt_line_id",
            table: "supplier_return_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_supplier_returns_purchase_orders_purchase_order_id",
            table: "supplier_returns");

        migrationBuilder.DropIndex(
            name: "ix_supplier_returns_purchase_order_id",
            table: "supplier_returns");

        migrationBuilder.DropIndex(
            name: "ix_supplier_return_lines_receipt_line_id",
            table: "supplier_return_lines");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PurchaseOrderLines_Returned",
            table: "purchase_order_lines");

        migrationBuilder.DropColumn(
            name: "purchase_order_id",
            table: "supplier_returns");

        migrationBuilder.DropColumn(
            name: "receipt_line_id",
            table: "supplier_return_lines");

        migrationBuilder.DropColumn(
            name: "returned_standard_quantity",
            table: "purchase_order_lines");
    }
}
