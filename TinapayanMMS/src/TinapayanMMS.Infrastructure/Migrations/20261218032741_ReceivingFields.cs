using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261218032741_ReceivingFields : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "receives_expiry",
            table: "stores_settings",
            type: "boolean",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<bool>(
            name: "receives_lot",
            table: "stores_settings",
            type: "boolean",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<bool>(
            name: "receives_sublocation",
            table: "stores_settings",
            type: "boolean",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<bool>(
            name: "receives_temperature",
            table: "stores_settings",
            type: "boolean",
            nullable: false,
            defaultValue: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "receives_expiry",
            table: "stores_settings");

        migrationBuilder.DropColumn(
            name: "receives_lot",
            table: "stores_settings");

        migrationBuilder.DropColumn(
            name: "receives_sublocation",
            table: "stores_settings");

        migrationBuilder.DropColumn(
            name: "receives_temperature",
            table: "stores_settings");
    }
}
