using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261218054932_ReceivingOnTheOrder : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "supplier_return_lines");

        migrationBuilder.DropTable(
            name: "receipt_lines");

        migrationBuilder.DropTable(
            name: "supplier_returns");

        migrationBuilder.DropTable(
            name: "receipts");

        migrationBuilder.CreateTable(
            name: "received_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                purchase_order_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                purchase_order_line_id = table.Column<int>(type: "integer", nullable: false),
                item_id = table.Column<int>(type: "integer", nullable: false),
                unit_id = table.Column<int>(type: "integer", nullable: false),
                uom_factor = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                standard_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                lot_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                expiry_date = table.Column<DateOnly>(type: "date", nullable: true),
                location_id = table.Column<int>(type: "integer", nullable: false),
                sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                temperature = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: true),
                lot_id = table.Column<int>(type: "integer", nullable: false),
                unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                received_on = table.Column<DateOnly>(type: "date", nullable: false),
                reference = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_received_lines", x => x.id);
                table.CheckConstraint("CK_ReceivedLines_Quantity", "quantity > 0 AND standard_quantity > 0 AND uom_factor > 0");
                table.ForeignKey(
                    name: "fk_received_lines_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_received_lines_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_received_lines_purchase_order_lines_purchase_order_line_id",
                    column: x => x.purchase_order_line_id,
                    principalTable: "purchase_order_lines",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_received_lines_purchase_orders_purchase_order_id",
                    column: x => x.purchase_order_id,
                    principalTable: "purchase_orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_received_lines_stock_lots_lot_id",
                    column: x => x.lot_id,
                    principalTable: "stock_lots",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_received_lines_units_of_measure_unit_id",
                    column: x => x.unit_id,
                    principalTable: "units_of_measure",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "returned_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                purchase_order_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                received_line_id = table.Column<int>(type: "integer", nullable: false),
                item_id = table.Column<int>(type: "integer", nullable: false),
                lot_id = table.Column<int>(type: "integer", nullable: false),
                location_id = table.Column<int>(type: "integer", nullable: false),
                sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                returned_on = table.Column<DateOnly>(type: "date", nullable: false),
                reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_returned_lines", x => x.id);
                table.CheckConstraint("CK_ReturnedLines_Quantity", "quantity > 0");
                table.ForeignKey(
                    name: "fk_returned_lines_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_returned_lines_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_returned_lines_purchase_orders_purchase_order_id",
                    column: x => x.purchase_order_id,
                    principalTable: "purchase_orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_returned_lines_received_lines_received_line_id",
                    column: x => x.received_line_id,
                    principalTable: "received_lines",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_returned_lines_stock_lots_lot_id",
                    column: x => x.lot_id,
                    principalTable: "stock_lots",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_received_lines_item_id",
            table: "received_lines",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_received_lines_location_id",
            table: "received_lines",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_received_lines_lot_id",
            table: "received_lines",
            column: "lot_id");

        migrationBuilder.CreateIndex(
            name: "ix_received_lines_purchase_order_id",
            table: "received_lines",
            column: "purchase_order_id");

        migrationBuilder.CreateIndex(
            name: "ix_received_lines_purchase_order_line_id",
            table: "received_lines",
            column: "purchase_order_line_id");

        migrationBuilder.CreateIndex(
            name: "ix_received_lines_unit_id",
            table: "received_lines",
            column: "unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_returned_lines_item_id",
            table: "returned_lines",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_returned_lines_location_id",
            table: "returned_lines",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_returned_lines_lot_id",
            table: "returned_lines",
            column: "lot_id");

        migrationBuilder.CreateIndex(
            name: "ix_returned_lines_purchase_order_id",
            table: "returned_lines",
            column: "purchase_order_id");

        migrationBuilder.CreateIndex(
            name: "ix_returned_lines_received_line_id",
            table: "returned_lines",
            column: "received_line_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "returned_lines");

        migrationBuilder.DropTable(
            name: "received_lines");

        migrationBuilder.CreateTable(
            name: "receipts",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                created_by_user_id = table.Column<int>(type: "integer", nullable: false),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "case_insensitive"),
                posted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                posted_by_user_id = table.Column<int>(type: "integer", nullable: true),
                purchase_order_id = table.Column<int>(type: "integer", nullable: true),
                received_on = table.Column<DateOnly>(type: "date", nullable: false),
                reference = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "case_insensitive"),
                remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                supplier_id = table.Column<int>(type: "integer", nullable: false),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                voided_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                voided_by_user_id = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_receipts", x => x.id);
                table.CheckConstraint("CK_Receipts_Number", "(status = 'Draft') = (number IS NULL)");
                table.ForeignKey(
                    name: "fk_receipts_purchase_orders_purchase_order_id",
                    column: x => x.purchase_order_id,
                    principalTable: "purchase_orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_receipts_suppliers_supplier_id",
                    column: x => x.supplier_id,
                    principalTable: "suppliers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_receipts_users_created_by_user_id",
                    column: x => x.created_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_receipts_users_posted_by_user_id",
                    column: x => x.posted_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_receipts_users_voided_by_user_id",
                    column: x => x.voided_by_user_id,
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
                created_by_user_id = table.Column<int>(type: "integer", nullable: false),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "case_insensitive"),
                posted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                posted_by_user_id = table.Column<int>(type: "integer", nullable: true),
                purchase_order_id = table.Column<int>(type: "integer", nullable: true),
                reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                returned_on = table.Column<DateOnly>(type: "date", nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                supplier_id = table.Column<int>(type: "integer", nullable: false),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                voided_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                voided_by_user_id = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_supplier_returns", x => x.id);
                table.CheckConstraint("CK_SupplierReturns_Number", "(status = 'Draft') = (number IS NULL)");
                table.ForeignKey(
                    name: "fk_supplier_returns_purchase_orders_purchase_order_id",
                    column: x => x.purchase_order_id,
                    principalTable: "purchase_orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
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
                table.ForeignKey(
                    name: "fk_supplier_returns_users_voided_by_user_id",
                    column: x => x.voided_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "receipt_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                expiry_date = table.Column<DateOnly>(type: "date", nullable: true),
                is_rejected = table.Column<bool>(type: "boolean", nullable: false),
                item_id = table.Column<int>(type: "integer", nullable: false),
                location_id = table.Column<int>(type: "integer", nullable: false),
                lot_id = table.Column<int>(type: "integer", nullable: true),
                lot_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                purchase_order_line_id = table.Column<int>(type: "integer", nullable: true),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                receipt_id = table.Column<int>(type: "integer", nullable: false),
                received_on = table.Column<DateOnly>(type: "date", nullable: true),
                reject_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive"),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                standard_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                temperature = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: true),
                unit_id = table.Column<int>(type: "integer", nullable: false),
                unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                uom_factor = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_receipt_lines", x => x.id);
                table.CheckConstraint("CK_ReceiptLines_Quantity", "quantity > 0 AND standard_quantity > 0 AND uom_factor > 0");
                table.ForeignKey(
                    name: "fk_receipt_lines_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_receipt_lines_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_receipt_lines_purchase_order_lines_purchase_order_line_id",
                    column: x => x.purchase_order_line_id,
                    principalTable: "purchase_order_lines",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_receipt_lines_receipts_receipt_id",
                    column: x => x.receipt_id,
                    principalTable: "receipts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_receipt_lines_stock_lots_lot_id",
                    column: x => x.lot_id,
                    principalTable: "stock_lots",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_receipt_lines_units_of_measure_unit_id",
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
                item_id = table.Column<int>(type: "integer", nullable: false),
                location_id = table.Column<int>(type: "integer", nullable: false),
                lot_id = table.Column<int>(type: "integer", nullable: false),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                receipt_line_id = table.Column<int>(type: "integer", nullable: true),
                returned_on = table.Column<DateOnly>(type: "date", nullable: true),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                supplier_return_id = table.Column<int>(type: "integer", nullable: false)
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
                    name: "fk_supplier_return_lines_receipt_lines_receipt_line_id",
                    column: x => x.receipt_line_id,
                    principalTable: "receipt_lines",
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
            name: "ix_receipt_lines_item_id",
            table: "receipt_lines",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_receipt_lines_location_id",
            table: "receipt_lines",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_receipt_lines_lot_id",
            table: "receipt_lines",
            column: "lot_id");

        migrationBuilder.CreateIndex(
            name: "ix_receipt_lines_purchase_order_line_id",
            table: "receipt_lines",
            column: "purchase_order_line_id");

        migrationBuilder.CreateIndex(
            name: "ix_receipt_lines_receipt_id",
            table: "receipt_lines",
            column: "receipt_id");

        migrationBuilder.CreateIndex(
            name: "ix_receipt_lines_unit_id",
            table: "receipt_lines",
            column: "unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_receipts_created_by_user_id",
            table: "receipts",
            column: "created_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_receipts_number",
            table: "receipts",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_receipts_posted_by_user_id",
            table: "receipts",
            column: "posted_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_receipts_purchase_order_id",
            table: "receipts",
            column: "purchase_order_id");

        migrationBuilder.CreateIndex(
            name: "ix_receipts_supplier_id",
            table: "receipts",
            column: "supplier_id");

        migrationBuilder.CreateIndex(
            name: "ix_receipts_voided_by_user_id",
            table: "receipts",
            column: "voided_by_user_id");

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
            name: "ix_supplier_return_lines_receipt_line_id",
            table: "supplier_return_lines",
            column: "receipt_line_id");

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
            name: "ix_supplier_returns_purchase_order_id",
            table: "supplier_returns",
            column: "purchase_order_id");

        migrationBuilder.CreateIndex(
            name: "ix_supplier_returns_supplier_id",
            table: "supplier_returns",
            column: "supplier_id");

        migrationBuilder.CreateIndex(
            name: "ix_supplier_returns_voided_by_user_id",
            table: "supplier_returns",
            column: "voided_by_user_id");
    }
}
