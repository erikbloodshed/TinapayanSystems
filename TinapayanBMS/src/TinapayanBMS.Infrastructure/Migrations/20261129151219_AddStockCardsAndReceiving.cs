using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace TinapayanBMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261129151219_AddStockCardsAndReceiving : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "stock_locations",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false, collation: "case_insensitive"),
                store = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_locations", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "stock_receipts",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                received_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                location_id = table.Column<int>(type: "integer", nullable: false),
                supplier = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                delivery_reference = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true, collation: "case_insensitive"),
                received_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                notes = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_receipts", x => x.id);
                table.ForeignKey(
                    name: "fk_stock_receipts_stock_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "stock_locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stock_movements",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                location_id = table.Column<int>(type: "integer", nullable: false),
                rms_material_id = table.Column<int>(type: "integer", nullable: false),
                material_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                lot = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false, collation: "case_insensitive"),
                expiry = table.Column<DateOnly>(type: "date", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                reference = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true, collation: "case_insensitive"),
                reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive"),
                by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                confirmed_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                receipt_id = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_movements", x => x.id);
                table.CheckConstraint("ck_stock_movements_quantity", "quantity <> 0");
                table.ForeignKey(
                    name: "fk_stock_movements_stock_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "stock_locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_movements_stock_receipts_receipt_id",
                    column: x => x.receipt_id,
                    principalTable: "stock_receipts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stock_receipt_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                stock_receipt_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                rms_material_id = table.Column<int>(type: "integer", nullable: false),
                material_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                lot = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false, collation: "case_insensitive"),
                expiry = table.Column<DateOnly>(type: "date", nullable: false),
                temperature_c = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                is_accepted = table.Column<bool>(type: "boolean", nullable: false),
                reject_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_receipt_lines", x => x.id);
                table.CheckConstraint("ck_stock_receipt_lines_quantity", "quantity > 0");
                table.ForeignKey(
                    name: "fk_stock_receipt_lines_stock_receipts_stock_receipt_id",
                    column: x => x.stock_receipt_id,
                    principalTable: "stock_receipts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            table: "stock_locations",
            columns: new[] { "id", "is_active", "name", "store" },
            values: new object[,]
            {
                { 1, true, "Pre-weigh", "PreWeigh" },
                { 2, true, "Warehouse", "Primary" }
            });

        migrationBuilder.CreateIndex(
            name: "ix_stock_locations_name",
            table: "stock_locations",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_stock_movements_location_id",
            table: "stock_movements",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_movements_receipt_id",
            table: "stock_movements",
            column: "receipt_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_movements_rms_material_id_location_id",
            table: "stock_movements",
            columns: new[] { "rms_material_id", "location_id" });

        migrationBuilder.CreateIndex(
            name: "ix_stock_receipt_lines_stock_receipt_id",
            table: "stock_receipt_lines",
            column: "stock_receipt_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_receipts_location_id",
            table: "stock_receipts",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_receipts_number",
            table: "stock_receipts",
            column: "number",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "stock_movements");

        migrationBuilder.DropTable(
            name: "stock_receipt_lines");

        migrationBuilder.DropTable(
            name: "stock_receipts");

        migrationBuilder.DropTable(
            name: "stock_locations");
    }
}
