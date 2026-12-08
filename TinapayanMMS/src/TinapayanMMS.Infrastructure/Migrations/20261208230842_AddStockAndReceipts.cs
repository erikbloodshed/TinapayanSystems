using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261208230842_AddStockAndReceipts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "receipts",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "case_insensitive"),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                received_on = table.Column<DateOnly>(type: "date", nullable: false),
                supplier_id = table.Column<int>(type: "integer", nullable: false),
                reference = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "case_insensitive"),
                remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                created_by_user_id = table.Column<int>(type: "integer", nullable: false),
                posted_by_user_id = table.Column<int>(type: "integer", nullable: true),
                posted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_receipts", x => x.id);
                table.CheckConstraint("CK_Receipts_Number", "(status = 'Draft') = (number IS NULL)");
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
            });

        migrationBuilder.CreateTable(
            name: "stock_lots",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                item_id = table.Column<int>(type: "integer", nullable: false),
                lot_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                expiry_date = table.Column<DateOnly>(type: "date", nullable: true),
                received_on = table.Column<DateOnly>(type: "date", nullable: false),
                supplier_id = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_lots", x => x.id);
                table.ForeignKey(
                    name: "fk_stock_lots_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_lots_suppliers_supplier_id",
                    column: x => x.supplier_id,
                    principalTable: "suppliers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "receipt_line",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                receipt_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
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
                is_rejected = table.Column<bool>(type: "boolean", nullable: false),
                reject_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive"),
                lot_id = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_receipt_line", x => x.id);
                table.CheckConstraint("CK_ReceiptLines_Quantity", "quantity > 0 AND standard_quantity > 0 AND uom_factor > 0");
                table.ForeignKey(
                    name: "fk_receipt_line_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_receipt_line_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_receipt_line_receipts_receipt_id",
                    column: x => x.receipt_id,
                    principalTable: "receipts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_receipt_line_stock_lots_lot_id",
                    column: x => x.lot_id,
                    principalTable: "stock_lots",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_receipt_line_units_of_measure_unit_id",
                    column: x => x.unit_id,
                    principalTable: "units_of_measure",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stock_levels",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                item_id = table.Column<int>(type: "integer", nullable: false),
                lot_id = table.Column<int>(type: "integer", nullable: false),
                location_id = table.Column<int>(type: "integer", nullable: false),
                sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_levels", x => x.id);
                table.CheckConstraint("CK_StockLevels_Quantity", "quantity >= 0");
                table.ForeignKey(
                    name: "fk_stock_levels_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_levels_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_levels_stock_lots_lot_id",
                    column: x => x.lot_id,
                    principalTable: "stock_lots",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stock_movements",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                occurred_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                item_id = table.Column<int>(type: "integer", nullable: false),
                lot_id = table.Column<int>(type: "integer", nullable: false),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                from_location_id = table.Column<int>(type: "integer", nullable: true),
                from_sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "case_insensitive"),
                to_location_id = table.Column<int>(type: "integer", nullable: true),
                to_sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "case_insensitive"),
                job_order = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "case_insensitive"),
                form_type = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false, collation: "case_insensitive"),
                form_id = table.Column<int>(type: "integer", nullable: false),
                form_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                user_id = table.Column<int>(type: "integer", nullable: false),
                remarks = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_movements", x => x.id);
                table.CheckConstraint("CK_StockMovements_Places", "from_location_id IS NOT NULL OR to_location_id IS NOT NULL");
                table.CheckConstraint("CK_StockMovements_Quantity", "quantity > 0");
                table.ForeignKey(
                    name: "fk_stock_movements_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_movements_locations_from_location_id",
                    column: x => x.from_location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_movements_locations_to_location_id",
                    column: x => x.to_location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_movements_stock_lots_lot_id",
                    column: x => x.lot_id,
                    principalTable: "stock_lots",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_movements_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_receipt_line_item_id",
            table: "receipt_line",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_receipt_line_location_id",
            table: "receipt_line",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_receipt_line_lot_id",
            table: "receipt_line",
            column: "lot_id");

        migrationBuilder.CreateIndex(
            name: "ix_receipt_line_receipt_id",
            table: "receipt_line",
            column: "receipt_id");

        migrationBuilder.CreateIndex(
            name: "ix_receipt_line_unit_id",
            table: "receipt_line",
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
            name: "ix_receipts_supplier_id",
            table: "receipts",
            column: "supplier_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_levels_item_id_lot_id_location_id_sublocation",
            table: "stock_levels",
            columns: new[] { "item_id", "lot_id", "location_id", "sublocation" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_stock_levels_location_id",
            table: "stock_levels",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_levels_lot_id",
            table: "stock_levels",
            column: "lot_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_lots_item_id_lot_number_expiry_date",
            table: "stock_lots",
            columns: new[] { "item_id", "lot_number", "expiry_date" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_stock_lots_supplier_id",
            table: "stock_lots",
            column: "supplier_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_movements_from_location_id",
            table: "stock_movements",
            column: "from_location_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_movements_item_id_occurred_at",
            table: "stock_movements",
            columns: new[] { "item_id", "occurred_at" });

        migrationBuilder.CreateIndex(
            name: "ix_stock_movements_job_order",
            table: "stock_movements",
            column: "job_order");

        migrationBuilder.CreateIndex(
            name: "ix_stock_movements_lot_id",
            table: "stock_movements",
            column: "lot_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_movements_to_location_id",
            table: "stock_movements",
            column: "to_location_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_movements_user_id",
            table: "stock_movements",
            column: "user_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "receipt_line");

        migrationBuilder.DropTable(
            name: "stock_levels");

        migrationBuilder.DropTable(
            name: "stock_movements");

        migrationBuilder.DropTable(
            name: "receipts");

        migrationBuilder.DropTable(
            name: "stock_lots");
    }
}
