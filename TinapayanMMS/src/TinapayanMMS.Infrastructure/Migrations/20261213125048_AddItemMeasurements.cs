using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261213125048_AddItemMeasurements : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "height",
            table: "items",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "height_unit",
            table: "items",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<decimal>(
            name: "length",
            table: "items",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "length_unit",
            table: "items",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<decimal>(
            name: "net_weight",
            table: "items",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "net_weight_unit",
            table: "items",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<decimal>(
            name: "width",
            table: "items",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "width_unit",
            table: "items",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddCheckConstraint(
            name: "CK_Items_Measurements",
            table: "items",
            sql: "(net_weight IS NULL OR net_weight > 0) AND (length IS NULL OR length > 0) AND (width IS NULL OR width > 0) AND (height IS NULL OR height > 0)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_Items_Measurements",
            table: "items");

        migrationBuilder.DropColumn(
            name: "height",
            table: "items");

        migrationBuilder.DropColumn(
            name: "height_unit",
            table: "items");

        migrationBuilder.DropColumn(
            name: "length",
            table: "items");

        migrationBuilder.DropColumn(
            name: "length_unit",
            table: "items");

        migrationBuilder.DropColumn(
            name: "net_weight",
            table: "items");

        migrationBuilder.DropColumn(
            name: "net_weight_unit",
            table: "items");

        migrationBuilder.DropColumn(
            name: "width",
            table: "items");

        migrationBuilder.DropColumn(
            name: "width_unit",
            table: "items");
    }
}
