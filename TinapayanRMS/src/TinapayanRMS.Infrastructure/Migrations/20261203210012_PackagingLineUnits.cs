using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanRMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261203210012_PackagingLineUnits : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_packaging_lines_raw_material_units_unit_id",
            table: "packaging_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_assembly_packaging_lines_raw_material_units_unit_id",
            table: "sub_assembly_packaging_lines");

        migrationBuilder.DropIndex(
            name: "ix_sub_assembly_packaging_lines_unit_id",
            table: "sub_assembly_packaging_lines");

        migrationBuilder.DropIndex(
            name: "ix_packaging_lines_unit_id",
            table: "packaging_lines");

        migrationBuilder.AddColumn<int>(
            name: "unit_of_measure_id",
            table: "sub_assembly_packaging_lines",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "unit_of_measure_id",
            table: "packaging_lines",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_sub_assembly_packaging_lines_unit_of_measure_id",
            table: "sub_assembly_packaging_lines",
            column: "unit_of_measure_id");

        migrationBuilder.CreateIndex(
            name: "ix_packaging_lines_unit_of_measure_id",
            table: "packaging_lines",
            column: "unit_of_measure_id");

        migrationBuilder.AddForeignKey(
            name: "fk_packaging_lines_units_of_measure_unit_of_measure_id",
            table: "packaging_lines",
            column: "unit_of_measure_id",
            principalTable: "units_of_measure",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_assembly_packaging_lines_units_of_measure_unit_of_measu",
            table: "sub_assembly_packaging_lines",
            column: "unit_of_measure_id",
            principalTable: "units_of_measure",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_packaging_lines_units_of_measure_unit_of_measure_id",
            table: "packaging_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_assembly_packaging_lines_units_of_measure_unit_of_measu",
            table: "sub_assembly_packaging_lines");

        migrationBuilder.DropIndex(
            name: "ix_sub_assembly_packaging_lines_unit_of_measure_id",
            table: "sub_assembly_packaging_lines");

        migrationBuilder.DropIndex(
            name: "ix_packaging_lines_unit_of_measure_id",
            table: "packaging_lines");

        migrationBuilder.DropColumn(
            name: "unit_of_measure_id",
            table: "sub_assembly_packaging_lines");

        migrationBuilder.DropColumn(
            name: "unit_of_measure_id",
            table: "packaging_lines");

        migrationBuilder.CreateIndex(
            name: "ix_sub_assembly_packaging_lines_unit_id",
            table: "sub_assembly_packaging_lines",
            column: "unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_packaging_lines_unit_id",
            table: "packaging_lines",
            column: "unit_id");

        migrationBuilder.AddForeignKey(
            name: "fk_packaging_lines_raw_material_units_unit_id",
            table: "packaging_lines",
            column: "unit_id",
            principalTable: "raw_material_units",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_assembly_packaging_lines_raw_material_units_unit_id",
            table: "sub_assembly_packaging_lines",
            column: "unit_id",
            principalTable: "raw_material_units",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }
}
