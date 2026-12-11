using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanRMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261207011731_DropKits : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_ingredient_add_in_lines_kits_kit_id",
            table: "ingredient_add_in_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_recipe_lines_kits_kit_id",
            table: "sub_recipe_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_usage_add_in_lines_kits_kit_id",
            table: "usage_add_in_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_usage_section_lines_kits_kit_id",
            table: "usage_section_lines");

        migrationBuilder.DropTable(
            name: "kits");

        migrationBuilder.DropIndex(
            name: "ix_usage_section_lines_kit_id",
            table: "usage_section_lines");

        migrationBuilder.DropIndex(
            name: "ix_usage_add_in_lines_kit_id",
            table: "usage_add_in_lines");

        migrationBuilder.DropIndex(
            name: "ix_sub_recipe_lines_kit_id",
            table: "sub_recipe_lines");

        migrationBuilder.DropIndex(
            name: "ix_ingredient_add_in_lines_kit_id",
            table: "ingredient_add_in_lines");

        migrationBuilder.DropColumn(
            name: "kit_id",
            table: "usage_section_lines");

        migrationBuilder.DropColumn(
            name: "kit_id",
            table: "usage_add_in_lines");

        migrationBuilder.DropColumn(
            name: "kit_id",
            table: "sub_recipe_lines");

        migrationBuilder.DropColumn(
            name: "kit_id",
            table: "ingredient_add_in_lines");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "kit_id",
            table: "usage_section_lines",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "kit_id",
            table: "usage_add_in_lines",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "kit_id",
            table: "sub_recipe_lines",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "kit_id",
            table: "ingredient_add_in_lines",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "kits",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                sort_order = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_kits", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_usage_section_lines_kit_id",
            table: "usage_section_lines",
            column: "kit_id");

        migrationBuilder.CreateIndex(
            name: "ix_usage_add_in_lines_kit_id",
            table: "usage_add_in_lines",
            column: "kit_id");

        migrationBuilder.CreateIndex(
            name: "ix_sub_recipe_lines_kit_id",
            table: "sub_recipe_lines",
            column: "kit_id");

        migrationBuilder.CreateIndex(
            name: "ix_ingredient_add_in_lines_kit_id",
            table: "ingredient_add_in_lines",
            column: "kit_id");

        migrationBuilder.CreateIndex(
            name: "ix_kits_name",
            table: "kits",
            column: "name",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "fk_ingredient_add_in_lines_kits_kit_id",
            table: "ingredient_add_in_lines",
            column: "kit_id",
            principalTable: "kits",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_recipe_lines_kits_kit_id",
            table: "sub_recipe_lines",
            column: "kit_id",
            principalTable: "kits",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_usage_add_in_lines_kits_kit_id",
            table: "usage_add_in_lines",
            column: "kit_id",
            principalTable: "kits",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_usage_section_lines_kits_kit_id",
            table: "usage_section_lines",
            column: "kit_id",
            principalTable: "kits",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }
}
