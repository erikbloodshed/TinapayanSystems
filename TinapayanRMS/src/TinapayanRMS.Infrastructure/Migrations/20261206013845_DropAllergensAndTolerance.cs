using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanRMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261206013845_DropAllergensAndTolerance : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_RawMaterials_TolerancePercent",
            table: "raw_materials");

        migrationBuilder.DropColumn(
            name: "allergens",
            table: "raw_materials");

        migrationBuilder.DropColumn(
            name: "tolerance_percent",
            table: "raw_materials");

        migrationBuilder.DropColumn(
            name: "show_allergens",
            table: "costing_defaults");

        migrationBuilder.DropColumn(
            name: "show_tolerance",
            table: "costing_defaults");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "allergens",
            table: "raw_materials",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<decimal>(
            name: "tolerance_percent",
            table: "raw_materials",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "show_allergens",
            table: "costing_defaults",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "show_tolerance",
            table: "costing_defaults",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddCheckConstraint(
            name: "CK_RawMaterials_TolerancePercent",
            table: "raw_materials",
            sql: "tolerance_percent IS NULL OR (tolerance_percent > 0 AND tolerance_percent <= 50)");
    }
}
