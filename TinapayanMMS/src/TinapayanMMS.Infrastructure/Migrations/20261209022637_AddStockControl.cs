using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261209022637_AddStockControl : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "count_sheets",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                counted_on = table.Column<DateOnly>(type: "date", nullable: false),
                remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                created_by_user_id = table.Column<int>(type: "integer", nullable: false),
                started_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                completed_by_user_id = table.Column<int>(type: "integer", nullable: true),
                completed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_count_sheets", x => x.id);
                table.ForeignKey(
                    name: "fk_count_sheets_users_completed_by_user_id",
                    column: x => x.completed_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_count_sheets_users_created_by_user_id",
                    column: x => x.created_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stock_adjustments",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "case_insensitive"),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                adjusted_on = table.Column<DateOnly>(type: "date", nullable: false),
                remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                created_by_user_id = table.Column<int>(type: "integer", nullable: false),
                posted_by_user_id = table.Column<int>(type: "integer", nullable: true),
                posted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_adjustments", x => x.id);
                table.ForeignKey(
                    name: "fk_stock_adjustments_users_created_by_user_id",
                    column: x => x.created_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_adjustments_users_posted_by_user_id",
                    column: x => x.posted_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stock_transfers",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "case_insensitive"),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                transferred_on = table.Column<DateOnly>(type: "date", nullable: false),
                remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                created_by_user_id = table.Column<int>(type: "integer", nullable: false),
                posted_by_user_id = table.Column<int>(type: "integer", nullable: true),
                posted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_transfers", x => x.id);
                table.ForeignKey(
                    name: "fk_stock_transfers_users_created_by_user_id",
                    column: x => x.created_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_transfers_users_posted_by_user_id",
                    column: x => x.posted_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "count_sheet_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                count_sheet_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                item_id = table.Column<int>(type: "integer", nullable: false),
                lot_id = table.Column<int>(type: "integer", nullable: false),
                location_id = table.Column<int>(type: "integer", nullable: false),
                sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                snapshot = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                counted = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_count_sheet_lines", x => x.id);
                table.CheckConstraint("CK_CountSheetLines_Quantities", "(snapshot IS NULL OR snapshot >= 0) AND (counted IS NULL OR counted >= 0)");
                table.ForeignKey(
                    name: "fk_count_sheet_lines_count_sheets_count_sheet_id",
                    column: x => x.count_sheet_id,
                    principalTable: "count_sheets",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_count_sheet_lines_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_count_sheet_lines_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_count_sheet_lines_stock_lots_lot_id",
                    column: x => x.lot_id,
                    principalTable: "stock_lots",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stock_adjustment_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                stock_adjustment_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                item_id = table.Column<int>(type: "integer", nullable: false),
                lot_id = table.Column<int>(type: "integer", nullable: true),
                lot_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                expiry_date = table.Column<DateOnly>(type: "date", nullable: true),
                location_id = table.Column<int>(type: "integer", nullable: false),
                sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                before = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                change = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                wastage_reason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_adjustment_lines", x => x.id);
                table.CheckConstraint("CK_StockAdjustmentLines_Quantities", "before >= 0 AND change <> 0");
                table.ForeignKey(
                    name: "fk_stock_adjustment_lines_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_adjustment_lines_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_adjustment_lines_stock_adjustments_stock_adjustment_id",
                    column: x => x.stock_adjustment_id,
                    principalTable: "stock_adjustments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_stock_adjustment_lines_stock_lots_lot_id",
                    column: x => x.lot_id,
                    principalTable: "stock_lots",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stock_transfer_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                stock_transfer_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                item_id = table.Column<int>(type: "integer", nullable: false),
                lot_id = table.Column<int>(type: "integer", nullable: false),
                from_location_id = table.Column<int>(type: "integer", nullable: false),
                from_sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                to_location_id = table.Column<int>(type: "integer", nullable: false),
                to_sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_transfer_lines", x => x.id);
                table.CheckConstraint("CK_StockTransferLines_Quantity", "quantity > 0");
                table.ForeignKey(
                    name: "fk_stock_transfer_lines_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_transfer_lines_locations_from_location_id",
                    column: x => x.from_location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_transfer_lines_locations_to_location_id",
                    column: x => x.to_location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_transfer_lines_stock_lots_lot_id",
                    column: x => x.lot_id,
                    principalTable: "stock_lots",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_transfer_lines_stock_transfers_stock_transfer_id",
                    column: x => x.stock_transfer_id,
                    principalTable: "stock_transfers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_count_sheet_lines_count_sheet_id",
            table: "count_sheet_lines",
            column: "count_sheet_id");

        migrationBuilder.CreateIndex(
            name: "ix_count_sheet_lines_item_id",
            table: "count_sheet_lines",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_count_sheet_lines_location_id",
            table: "count_sheet_lines",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_count_sheet_lines_lot_id",
            table: "count_sheet_lines",
            column: "lot_id");

        migrationBuilder.CreateIndex(
            name: "ix_count_sheets_completed_by_user_id",
            table: "count_sheets",
            column: "completed_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_count_sheets_created_by_user_id",
            table: "count_sheets",
            column: "created_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_count_sheets_number",
            table: "count_sheets",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_stock_adjustment_lines_item_id",
            table: "stock_adjustment_lines",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_adjustment_lines_location_id",
            table: "stock_adjustment_lines",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_adjustment_lines_lot_id",
            table: "stock_adjustment_lines",
            column: "lot_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_adjustment_lines_stock_adjustment_id",
            table: "stock_adjustment_lines",
            column: "stock_adjustment_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_adjustments_created_by_user_id",
            table: "stock_adjustments",
            column: "created_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_adjustments_number",
            table: "stock_adjustments",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_stock_adjustments_posted_by_user_id",
            table: "stock_adjustments",
            column: "posted_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_adjustments_status",
            table: "stock_adjustments",
            column: "status");

        migrationBuilder.CreateIndex(
            name: "ix_stock_transfer_lines_from_location_id",
            table: "stock_transfer_lines",
            column: "from_location_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_transfer_lines_item_id",
            table: "stock_transfer_lines",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_transfer_lines_lot_id",
            table: "stock_transfer_lines",
            column: "lot_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_transfer_lines_stock_transfer_id",
            table: "stock_transfer_lines",
            column: "stock_transfer_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_transfer_lines_to_location_id",
            table: "stock_transfer_lines",
            column: "to_location_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_transfers_created_by_user_id",
            table: "stock_transfers",
            column: "created_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_transfers_number",
            table: "stock_transfers",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_stock_transfers_posted_by_user_id",
            table: "stock_transfers",
            column: "posted_by_user_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "count_sheet_lines");

        migrationBuilder.DropTable(
            name: "stock_adjustment_lines");

        migrationBuilder.DropTable(
            name: "stock_transfer_lines");

        migrationBuilder.DropTable(
            name: "count_sheets");

        migrationBuilder.DropTable(
            name: "stock_adjustments");

        migrationBuilder.DropTable(
            name: "stock_transfers");
    }
}
