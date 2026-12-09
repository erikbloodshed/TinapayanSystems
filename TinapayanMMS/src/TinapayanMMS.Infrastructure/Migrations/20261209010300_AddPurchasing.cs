using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261209010300_AddPurchasing : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_receipt_line_items_item_id",
            table: "receipt_line");

        migrationBuilder.DropForeignKey(
            name: "fk_receipt_line_locations_location_id",
            table: "receipt_line");

        migrationBuilder.DropForeignKey(
            name: "fk_receipt_line_receipts_receipt_id",
            table: "receipt_line");

        migrationBuilder.DropForeignKey(
            name: "fk_receipt_line_stock_lots_lot_id",
            table: "receipt_line");

        migrationBuilder.DropForeignKey(
            name: "fk_receipt_line_units_of_measure_unit_id",
            table: "receipt_line");

        migrationBuilder.DropPrimaryKey(
            name: "pk_receipt_line",
            table: "receipt_line");

        migrationBuilder.RenameTable(
            name: "receipt_line",
            newName: "receipt_lines");

        migrationBuilder.RenameIndex(
            name: "ix_receipt_line_unit_id",
            table: "receipt_lines",
            newName: "ix_receipt_lines_unit_id");

        migrationBuilder.RenameIndex(
            name: "ix_receipt_line_receipt_id",
            table: "receipt_lines",
            newName: "ix_receipt_lines_receipt_id");

        migrationBuilder.RenameIndex(
            name: "ix_receipt_line_lot_id",
            table: "receipt_lines",
            newName: "ix_receipt_lines_lot_id");

        migrationBuilder.RenameIndex(
            name: "ix_receipt_line_location_id",
            table: "receipt_lines",
            newName: "ix_receipt_lines_location_id");

        migrationBuilder.RenameIndex(
            name: "ix_receipt_line_item_id",
            table: "receipt_lines",
            newName: "ix_receipt_lines_item_id");

        migrationBuilder.AddColumn<int>(
            name: "purchase_order_id",
            table: "receipts",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "purchase_order_line_id",
            table: "receipt_lines",
            type: "integer",
            nullable: true);

        migrationBuilder.AddPrimaryKey(
            name: "pk_receipt_lines",
            table: "receipt_lines",
            column: "id");

        migrationBuilder.CreateTable(
            name: "purchase_orders",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "case_insensitive"),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                ordered_on = table.Column<DateOnly>(type: "date", nullable: false),
                supplier_id = table.Column<int>(type: "integer", nullable: false),
                expected_on = table.Column<DateOnly>(type: "date", nullable: true),
                remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                created_by_user_id = table.Column<int>(type: "integer", nullable: false),
                approved_by_user_id = table.Column<int>(type: "integer", nullable: true),
                approved_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_purchase_orders", x => x.id);
                table.ForeignKey(
                    name: "fk_purchase_orders_suppliers_supplier_id",
                    column: x => x.supplier_id,
                    principalTable: "suppliers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_purchase_orders_users_approved_by_user_id",
                    column: x => x.approved_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_purchase_orders_users_created_by_user_id",
                    column: x => x.created_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "supplier_returns",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "case_insensitive"),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                returned_on = table.Column<DateOnly>(type: "date", nullable: false),
                supplier_id = table.Column<int>(type: "integer", nullable: false),
                reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                created_by_user_id = table.Column<int>(type: "integer", nullable: false),
                posted_by_user_id = table.Column<int>(type: "integer", nullable: true),
                posted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_supplier_returns", x => x.id);
                table.CheckConstraint("CK_SupplierReturns_Number", "(status = 'Draft') = (number IS NULL)");
                table.ForeignKey(
                    name: "fk_supplier_returns_suppliers_supplier_id",
                    column: x => x.supplier_id,
                    principalTable: "suppliers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_supplier_returns_users_created_by_user_id",
                    column: x => x.created_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_supplier_returns_users_posted_by_user_id",
                    column: x => x.posted_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "purchase_order_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                purchase_order_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                item_id = table.Column<int>(type: "integer", nullable: false),
                unit_id = table.Column<int>(type: "integer", nullable: false),
                uom_factor = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                standard_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                approved_unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                received_standard_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_purchase_order_lines", x => x.id);
                table.CheckConstraint("CK_PurchaseOrderLines_Quantities", "quantity > 0 AND standard_quantity > 0 AND uom_factor > 0 AND unit_price >= 0 AND received_standard_quantity >= 0");
                table.ForeignKey(
                    name: "fk_purchase_order_lines_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_purchase_order_lines_purchase_orders_purchase_order_id",
                    column: x => x.purchase_order_id,
                    principalTable: "purchase_orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_purchase_order_lines_units_of_measure_unit_id",
                    column: x => x.unit_id,
                    principalTable: "units_of_measure",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "supplier_return_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                supplier_return_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                item_id = table.Column<int>(type: "integer", nullable: false),
                lot_id = table.Column<int>(type: "integer", nullable: false),
                location_id = table.Column<int>(type: "integer", nullable: false),
                sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_supplier_return_lines", x => x.id);
                table.CheckConstraint("CK_SupplierReturnLines_Quantity", "quantity > 0");
                table.ForeignKey(
                    name: "fk_supplier_return_lines_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_supplier_return_lines_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_supplier_return_lines_stock_lots_lot_id",
                    column: x => x.lot_id,
                    principalTable: "stock_lots",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_supplier_return_lines_supplier_returns_supplier_return_id",
                    column: x => x.supplier_return_id,
                    principalTable: "supplier_returns",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_receipts_purchase_order_id",
            table: "receipts",
            column: "purchase_order_id");

        migrationBuilder.CreateIndex(
            name: "ix_receipt_lines_purchase_order_line_id",
            table: "receipt_lines",
            column: "purchase_order_line_id");

        migrationBuilder.CreateIndex(
            name: "ix_purchase_order_lines_item_id",
            table: "purchase_order_lines",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_purchase_order_lines_purchase_order_id",
            table: "purchase_order_lines",
            column: "purchase_order_id");

        migrationBuilder.CreateIndex(
            name: "ix_purchase_order_lines_unit_id",
            table: "purchase_order_lines",
            column: "unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_purchase_orders_approved_by_user_id",
            table: "purchase_orders",
            column: "approved_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_purchase_orders_created_by_user_id",
            table: "purchase_orders",
            column: "created_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_purchase_orders_number",
            table: "purchase_orders",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_purchase_orders_status",
            table: "purchase_orders",
            column: "status");

        migrationBuilder.CreateIndex(
            name: "ix_purchase_orders_supplier_id",
            table: "purchase_orders",
            column: "supplier_id");

        migrationBuilder.CreateIndex(
            name: "ix_supplier_return_lines_item_id",
            table: "supplier_return_lines",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_supplier_return_lines_location_id",
            table: "supplier_return_lines",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_supplier_return_lines_lot_id",
            table: "supplier_return_lines",
            column: "lot_id");

        migrationBuilder.CreateIndex(
            name: "ix_supplier_return_lines_supplier_return_id",
            table: "supplier_return_lines",
            column: "supplier_return_id");

        migrationBuilder.CreateIndex(
            name: "ix_supplier_returns_created_by_user_id",
            table: "supplier_returns",
            column: "created_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_supplier_returns_number",
            table: "supplier_returns",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_supplier_returns_posted_by_user_id",
            table: "supplier_returns",
            column: "posted_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_supplier_returns_supplier_id",
            table: "supplier_returns",
            column: "supplier_id");

        migrationBuilder.AddForeignKey(
            name: "fk_receipt_lines_items_item_id",
            table: "receipt_lines",
            column: "item_id",
            principalTable: "items",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_receipt_lines_locations_location_id",
            table: "receipt_lines",
            column: "location_id",
            principalTable: "locations",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_receipt_lines_purchase_order_lines_purchase_order_line_id",
            table: "receipt_lines",
            column: "purchase_order_line_id",
            principalTable: "purchase_order_lines",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_receipt_lines_receipts_receipt_id",
            table: "receipt_lines",
            column: "receipt_id",
            principalTable: "receipts",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_receipt_lines_stock_lots_lot_id",
            table: "receipt_lines",
            column: "lot_id",
            principalTable: "stock_lots",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_receipt_lines_units_of_measure_unit_id",
            table: "receipt_lines",
            column: "unit_id",
            principalTable: "units_of_measure",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_receipts_purchase_orders_purchase_order_id",
            table: "receipts",
            column: "purchase_order_id",
            principalTable: "purchase_orders",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_receipt_lines_items_item_id",
            table: "receipt_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_receipt_lines_locations_location_id",
            table: "receipt_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_receipt_lines_purchase_order_lines_purchase_order_line_id",
            table: "receipt_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_receipt_lines_receipts_receipt_id",
            table: "receipt_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_receipt_lines_stock_lots_lot_id",
            table: "receipt_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_receipt_lines_units_of_measure_unit_id",
            table: "receipt_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_receipts_purchase_orders_purchase_order_id",
            table: "receipts");

        migrationBuilder.DropTable(
            name: "purchase_order_lines");

        migrationBuilder.DropTable(
            name: "supplier_return_lines");

        migrationBuilder.DropTable(
            name: "purchase_orders");

        migrationBuilder.DropTable(
            name: "supplier_returns");

        migrationBuilder.DropIndex(
            name: "ix_receipts_purchase_order_id",
            table: "receipts");

        migrationBuilder.DropPrimaryKey(
            name: "pk_receipt_lines",
            table: "receipt_lines");

        migrationBuilder.DropIndex(
            name: "ix_receipt_lines_purchase_order_line_id",
            table: "receipt_lines");

        migrationBuilder.DropColumn(
            name: "purchase_order_id",
            table: "receipts");

        migrationBuilder.DropColumn(
            name: "purchase_order_line_id",
            table: "receipt_lines");

        migrationBuilder.RenameTable(
            name: "receipt_lines",
            newName: "receipt_line");

        migrationBuilder.RenameIndex(
            name: "ix_receipt_lines_unit_id",
            table: "receipt_line",
            newName: "ix_receipt_line_unit_id");

        migrationBuilder.RenameIndex(
            name: "ix_receipt_lines_receipt_id",
            table: "receipt_line",
            newName: "ix_receipt_line_receipt_id");

        migrationBuilder.RenameIndex(
            name: "ix_receipt_lines_lot_id",
            table: "receipt_line",
            newName: "ix_receipt_line_lot_id");

        migrationBuilder.RenameIndex(
            name: "ix_receipt_lines_location_id",
            table: "receipt_line",
            newName: "ix_receipt_line_location_id");

        migrationBuilder.RenameIndex(
            name: "ix_receipt_lines_item_id",
            table: "receipt_line",
            newName: "ix_receipt_line_item_id");

        migrationBuilder.AddPrimaryKey(
            name: "pk_receipt_line",
            table: "receipt_line",
            column: "id");

        migrationBuilder.AddForeignKey(
            name: "fk_receipt_line_items_item_id",
            table: "receipt_line",
            column: "item_id",
            principalTable: "items",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_receipt_line_locations_location_id",
            table: "receipt_line",
            column: "location_id",
            principalTable: "locations",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_receipt_line_receipts_receipt_id",
            table: "receipt_line",
            column: "receipt_id",
            principalTable: "receipts",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_receipt_line_stock_lots_lot_id",
            table: "receipt_line",
            column: "lot_id",
            principalTable: "stock_lots",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_receipt_line_units_of_measure_unit_id",
            table: "receipt_line",
            column: "unit_id",
            principalTable: "units_of_measure",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }
}
