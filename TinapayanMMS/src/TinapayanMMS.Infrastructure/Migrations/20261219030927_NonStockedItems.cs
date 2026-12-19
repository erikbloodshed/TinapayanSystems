using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261219030927_NonStockedItems : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<int>(
            name: "lot_id",
            table: "release_lines",
            type: "integer",
            nullable: true,
            oldClrType: typeof(int),
            oldType: "integer");

        migrationBuilder.AlterColumn<int>(
            name: "lot_id",
            table: "received_lines",
            type: "integer",
            nullable: true,
            oldClrType: typeof(int),
            oldType: "integer");

        migrationBuilder.AddColumn<string>(
            name: "inventory_type",
            table: "items",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "Stocked");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ReleaseLines_NoStock",
            table: "release_lines",
            sql: "lot_id IS NOT NULL OR sublocation = ''");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ReceivedLines_NoStock",
            table: "received_lines",
            sql: "lot_id IS NOT NULL OR (lot_number = '' AND sublocation = '' AND expiry_date IS NULL)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_ReleaseLines_NoStock",
            table: "release_lines");

        migrationBuilder.DropCheckConstraint(
            name: "CK_ReceivedLines_NoStock",
            table: "received_lines");

        migrationBuilder.DropColumn(
            name: "inventory_type",
            table: "items");

        migrationBuilder.AlterColumn<int>(
            name: "lot_id",
            table: "release_lines",
            type: "integer",
            nullable: false,
            defaultValue: 0,
            oldClrType: typeof(int),
            oldType: "integer",
            oldNullable: true);

        migrationBuilder.AlterColumn<int>(
            name: "lot_id",
            table: "received_lines",
            type: "integer",
            nullable: false,
            defaultValue: 0,
            oldClrType: typeof(int),
            oldType: "integer",
            oldNullable: true);
    }
}
