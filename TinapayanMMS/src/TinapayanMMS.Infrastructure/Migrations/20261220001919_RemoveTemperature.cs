using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261220001919_RemoveTemperature : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "receives_temperature",
            table: "stores_settings");

        migrationBuilder.DropColumn(
            name: "temperature",
            table: "received_lines");

        migrationBuilder.AlterColumn<bool>(
            name: "receives_sublocation",
            table: "stores_settings",
            type: "boolean",
            nullable: false,
            defaultValue: false,
            oldClrType: typeof(bool),
            oldType: "boolean",
            oldDefaultValue: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<bool>(
            name: "receives_sublocation",
            table: "stores_settings",
            type: "boolean",
            nullable: false,
            defaultValue: true,
            oldClrType: typeof(bool),
            oldType: "boolean",
            oldDefaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "receives_temperature",
            table: "stores_settings",
            type: "boolean",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<decimal>(
            name: "temperature",
            table: "received_lines",
            type: "numeric(5,1)",
            precision: 5,
            scale: 1,
            nullable: true);
    }
}
