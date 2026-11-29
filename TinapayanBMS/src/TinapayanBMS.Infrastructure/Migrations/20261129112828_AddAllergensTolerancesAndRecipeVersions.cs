using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanBMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261129112828_AddAllergensTolerancesAndRecipeVersions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "recipe_version",
            table: "recipe_products",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "recipe_version_saved_at",
            table: "recipe_products",
            type: "timestamp without time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "allergens",
            table: "recipe_ingredients",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<decimal>(
            name: "tolerance_percent",
            table: "recipe_ingredients",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "tolerance_percent",
            table: "pack_lines",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "allergens",
            table: "batch_sheets",
            type: "character varying(500)",
            maxLength: 500,
            nullable: false,
            defaultValue: "",
            collation: "case_insensitive");

        migrationBuilder.AddColumn<string>(
            name: "recipe_version",
            table: "batch_sheets",
            type: "character varying(500)",
            maxLength: 500,
            nullable: false,
            defaultValue: "",
            collation: "case_insensitive");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "recipe_version",
            table: "recipe_products");

        migrationBuilder.DropColumn(
            name: "recipe_version_saved_at",
            table: "recipe_products");

        migrationBuilder.DropColumn(
            name: "allergens",
            table: "recipe_ingredients");

        migrationBuilder.DropColumn(
            name: "tolerance_percent",
            table: "recipe_ingredients");

        migrationBuilder.DropColumn(
            name: "tolerance_percent",
            table: "pack_lines");

        migrationBuilder.DropColumn(
            name: "allergens",
            table: "batch_sheets");

        migrationBuilder.DropColumn(
            name: "recipe_version",
            table: "batch_sheets");
    }
}
