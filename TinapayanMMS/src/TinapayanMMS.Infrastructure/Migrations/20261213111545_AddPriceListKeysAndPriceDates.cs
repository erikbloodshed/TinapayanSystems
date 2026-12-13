using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261213111545_AddPriceListKeysAndPriceDates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "priced_on",
            table: "supplier_items",
            type: "date",
            nullable: true);

        migrationBuilder.AlterColumn<int>(
            name: "user_id",
            table: "app_keys",
            type: "integer",
            nullable: true,
            oldClrType: typeof(int),
            oldType: "integer");

        migrationBuilder.AlterColumn<int>(
            name: "department_id",
            table: "app_keys",
            type: "integer",
            nullable: true,
            oldClrType: typeof(int),
            oldType: "integer");

        migrationBuilder.AddColumn<int>(
            name: "opens",
            table: "app_keys",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddCheckConstraint(
            name: "CK_AppKeys_Opens",
            table: "app_keys",
            sql: "opens = 1 OR (opens = 0 AND user_id IS NOT NULL AND department_id IS NOT NULL)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_AppKeys_Opens",
            table: "app_keys");

        migrationBuilder.DropColumn(
            name: "priced_on",
            table: "supplier_items");

        migrationBuilder.DropColumn(
            name: "opens",
            table: "app_keys");

        migrationBuilder.AlterColumn<int>(
            name: "user_id",
            table: "app_keys",
            type: "integer",
            nullable: false,
            defaultValue: 0,
            oldClrType: typeof(int),
            oldType: "integer",
            oldNullable: true);

        migrationBuilder.AlterColumn<int>(
            name: "department_id",
            table: "app_keys",
            type: "integer",
            nullable: false,
            defaultValue: 0,
            oldClrType: typeof(int),
            oldType: "integer",
            oldNullable: true);
    }
}
