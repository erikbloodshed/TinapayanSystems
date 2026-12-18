using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261218160811_RemoveItemCode : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_items_code",
            table: "items");

        migrationBuilder.DropColumn(
            name: "code",
            table: "items");

        migrationBuilder.DropColumn(
            name: "code_format",
            table: "item_categories");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "code",
            table: "items",
            type: "character varying(30)",
            maxLength: 30,
            nullable: false,
            defaultValue: "",
            collation: "case_insensitive");

        migrationBuilder.AddColumn<string>(
            name: "code_format",
            table: "item_categories",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.CreateIndex(
            name: "ix_items_code",
            table: "items",
            column: "code",
            unique: true);
    }
}
