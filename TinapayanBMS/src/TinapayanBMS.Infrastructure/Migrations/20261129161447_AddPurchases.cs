using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanBMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261129161447_AddPurchases : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "purchase_id",
            table: "stock_receipts",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "purchase_needed_by",
            table: "material_requirement_lines",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "purchase_number",
            table: "material_requirement_lines",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.CreateTable(
            name: "purchases",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                raised_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                raised_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                supplier = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                needed_by = table.Column<DateOnly>(type: "date", nullable: false),
                material_requirement_id = table.Column<int>(type: "integer", nullable: true),
                estimated_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                approved = table.Column<bool>(type: "boolean", nullable: true),
                decided_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                decided_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                decline_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive"),
                confirmed_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                ordered_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                ordered_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_purchases", x => x.id);
                table.CheckConstraint("ck_purchases_costs", "estimated_cost >= 0 AND (confirmed_cost IS NULL OR confirmed_cost >= 0)");
                table.ForeignKey(
                    name: "fk_purchases_material_requirements_material_requirement_id",
                    column: x => x.material_requirement_id,
                    principalTable: "material_requirements",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "purchase_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                purchase_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                rms_material_id = table.Column<int>(type: "integer", nullable: false),
                material_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                grams = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                buy_text = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false, collation: "case_insensitive"),
                estimated_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_purchase_lines", x => x.id);
                table.CheckConstraint("ck_purchase_lines_grams", "grams > 0");
                table.ForeignKey(
                    name: "fk_purchase_lines_purchases_purchase_id",
                    column: x => x.purchase_id,
                    principalTable: "purchases",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_stock_receipts_purchase_id",
            table: "stock_receipts",
            column: "purchase_id");

        migrationBuilder.CreateIndex(
            name: "ix_purchase_lines_purchase_id",
            table: "purchase_lines",
            column: "purchase_id");

        migrationBuilder.CreateIndex(
            name: "ix_purchases_material_requirement_id",
            table: "purchases",
            column: "material_requirement_id");

        migrationBuilder.CreateIndex(
            name: "ix_purchases_number",
            table: "purchases",
            column: "number",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "fk_stock_receipts_purchases_purchase_id",
            table: "stock_receipts",
            column: "purchase_id",
            principalTable: "purchases",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_stock_receipts_purchases_purchase_id",
            table: "stock_receipts");

        migrationBuilder.DropTable(
            name: "purchase_lines");

        migrationBuilder.DropTable(
            name: "purchases");

        migrationBuilder.DropIndex(
            name: "ix_stock_receipts_purchase_id",
            table: "stock_receipts");

        migrationBuilder.DropColumn(
            name: "purchase_id",
            table: "stock_receipts");

        migrationBuilder.DropColumn(
            name: "purchase_needed_by",
            table: "material_requirement_lines");

        migrationBuilder.DropColumn(
            name: "purchase_number",
            table: "material_requirement_lines");
    }
}
