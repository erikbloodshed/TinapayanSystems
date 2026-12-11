using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanBMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261129074411_AddMadeIngredientSheetsAndFingerprints : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "recipe_fingerprint",
            table: "packs",
            type: "character varying(16)",
            maxLength: 16,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AlterColumn<int>(
            name: "rms_sub_assembly_id",
            table: "batch_sheets",
            type: "integer",
            nullable: true,
            oldClrType: typeof(int),
            oldType: "integer");

        migrationBuilder.AddColumn<int>(
            name: "rms_ingredient_id",
            table: "batch_sheets",
            type: "integer",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "recipe_fingerprint",
            table: "packs");

        migrationBuilder.DropColumn(
            name: "rms_ingredient_id",
            table: "batch_sheets");

        migrationBuilder.AlterColumn<int>(
            name: "rms_sub_assembly_id",
            table: "batch_sheets",
            type: "integer",
            nullable: false,
            defaultValue: 0,
            oldClrType: typeof(int),
            oldType: "integer",
            oldNullable: true);
    }
}
