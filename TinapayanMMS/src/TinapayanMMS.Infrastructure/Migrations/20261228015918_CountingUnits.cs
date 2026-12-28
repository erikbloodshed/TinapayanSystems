using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261228015918_CountingUnits : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "counts_in",
            table: "items",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "StandardUnit");

        migrationBuilder.AddColumn<decimal>(
            name: "loose",
            table: "count_sheet_lines",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "packs",
            table: "count_sheet_lines",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "unit_id",
            table: "count_sheet_lines",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "uom_factor",
            table: "count_sheet_lines",
            type: "numeric(18,6)",
            precision: 18,
            scale: 6,
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_Items_CountsIn",
            table: "items",
            sql: "(counts_in <> 'PurchasingUnit' OR purchasing_unit_id IS NOT NULL) AND (counts_in <> 'IssuingUnit' OR issuing_unit_id IS NOT NULL)");

        migrationBuilder.CreateIndex(
            name: "ix_count_sheet_lines_unit_id",
            table: "count_sheet_lines",
            column: "unit_id");

        migrationBuilder.AddCheckConstraint(
            name: "CK_CountSheetLines_Unit",
            table: "count_sheet_lines",
            sql: "(unit_id IS NULL) = (uom_factor IS NULL) AND (uom_factor IS NULL OR uom_factor > 0) AND (packs IS NULL OR packs >= 0) AND (loose IS NULL OR loose >= 0) AND (CASE WHEN unit_id IS NULL THEN packs IS NULL AND loose IS NULL ELSE (counted IS NULL) = (packs IS NULL AND loose IS NULL) END)");

        migrationBuilder.AddForeignKey(
            name: "fk_count_sheet_lines_units_of_measure_unit_id",
            table: "count_sheet_lines",
            column: "unit_id",
            principalTable: "units_of_measure",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_count_sheet_lines_units_of_measure_unit_id",
            table: "count_sheet_lines");

        migrationBuilder.DropCheckConstraint(
            name: "CK_Items_CountsIn",
            table: "items");

        migrationBuilder.DropIndex(
            name: "ix_count_sheet_lines_unit_id",
            table: "count_sheet_lines");

        migrationBuilder.DropCheckConstraint(
            name: "CK_CountSheetLines_Unit",
            table: "count_sheet_lines");

        migrationBuilder.DropColumn(
            name: "counts_in",
            table: "items");

        migrationBuilder.DropColumn(
            name: "loose",
            table: "count_sheet_lines");

        migrationBuilder.DropColumn(
            name: "packs",
            table: "count_sheet_lines");

        migrationBuilder.DropColumn(
            name: "unit_id",
            table: "count_sheet_lines");

        migrationBuilder.DropColumn(
            name: "uom_factor",
            table: "count_sheet_lines");
    }
}
