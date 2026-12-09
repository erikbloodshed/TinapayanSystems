using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261209092430_AddLocationAddressAndDefaults : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "default_location_id",
            table: "users",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "address",
            table: "locations",
            type: "character varying(200)",
            maxLength: 200,
            nullable: false,
            defaultValue: "",
            collation: "case_insensitive");

        migrationBuilder.AddColumn<bool>(
            name: "is_default",
            table: "locations",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.UpdateData(
            table: "locations",
            keyColumn: "id",
            keyValue: 1,
            columns: new[] { "address", "is_default" },
            values: new object[] { "", true });

        migrationBuilder.CreateIndex(
            name: "ix_users_default_location_id",
            table: "users",
            column: "default_location_id");

        migrationBuilder.AddForeignKey(
            name: "fk_users_locations_default_location_id",
            table: "users",
            column: "default_location_id",
            principalTable: "locations",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_users_locations_default_location_id",
            table: "users");

        migrationBuilder.DropIndex(
            name: "ix_users_default_location_id",
            table: "users");

        migrationBuilder.DropColumn(
            name: "default_location_id",
            table: "users");

        migrationBuilder.DropColumn(
            name: "address",
            table: "locations");

        migrationBuilder.DropColumn(
            name: "is_default",
            table: "locations");
    }
}
