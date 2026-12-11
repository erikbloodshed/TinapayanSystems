using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanRMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261205142916_IngredientAddInKits : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "kit_id",
            table: "ingredient_add_in_lines",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_ingredient_add_in_lines_kit_id",
            table: "ingredient_add_in_lines",
            column: "kit_id");

        migrationBuilder.AddForeignKey(
            name: "fk_ingredient_add_in_lines_kits_kit_id",
            table: "ingredient_add_in_lines",
            column: "kit_id",
            principalTable: "kits",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_ingredient_add_in_lines_kits_kit_id",
            table: "ingredient_add_in_lines");

        migrationBuilder.DropIndex(
            name: "ix_ingredient_add_in_lines_kit_id",
            table: "ingredient_add_in_lines");

        migrationBuilder.DropColumn(
            name: "kit_id",
            table: "ingredient_add_in_lines");
    }
}
