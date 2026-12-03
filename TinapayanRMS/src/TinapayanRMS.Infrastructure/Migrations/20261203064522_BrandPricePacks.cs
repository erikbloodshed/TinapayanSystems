using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanRMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261203064522_BrandPricePacks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "preferred_supplier",
            table: "raw_materials",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<decimal>(
            name: "base_units_per_pack",
            table: "raw_material_price_histories",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<decimal>(
            name: "contents_quantity",
            table: "raw_material_price_histories",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<int>(
            name: "contents_unit_id",
            table: "raw_material_price_histories",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "pack_unit_id",
            table: "raw_material_price_histories",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "supplier",
            table: "raw_material_price_histories",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<decimal>(
            name: "base_units_per_pack",
            table: "raw_material_brand_prices",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<decimal>(
            name: "contents_quantity",
            table: "raw_material_brand_prices",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<int>(
            name: "contents_unit_id",
            table: "raw_material_brand_prices",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "pack_unit_id",
            table: "raw_material_brand_prices",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "supplier",
            table: "raw_material_brand_prices",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.CreateIndex(
            name: "ix_raw_material_price_histories_contents_unit_id",
            table: "raw_material_price_histories",
            column: "contents_unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_raw_material_price_histories_pack_unit_id",
            table: "raw_material_price_histories",
            column: "pack_unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_raw_material_brand_prices_contents_unit_id",
            table: "raw_material_brand_prices",
            column: "contents_unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_raw_material_brand_prices_pack_unit_id",
            table: "raw_material_brand_prices",
            column: "pack_unit_id");

        migrationBuilder.AddForeignKey(
            name: "fk_raw_material_brand_prices_units_of_measure_contents_unit_id",
            table: "raw_material_brand_prices",
            column: "contents_unit_id",
            principalTable: "units_of_measure",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_raw_material_brand_prices_units_of_measure_pack_unit_id",
            table: "raw_material_brand_prices",
            column: "pack_unit_id",
            principalTable: "units_of_measure",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_raw_material_price_histories_units_of_measure_contents_unit",
            table: "raw_material_price_histories",
            column: "contents_unit_id",
            principalTable: "units_of_measure",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_raw_material_price_histories_units_of_measure_pack_unit_id",
            table: "raw_material_price_histories",
            column: "pack_unit_id",
            principalTable: "units_of_measure",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_raw_material_brand_prices_units_of_measure_contents_unit_id",
            table: "raw_material_brand_prices");

        migrationBuilder.DropForeignKey(
            name: "fk_raw_material_brand_prices_units_of_measure_pack_unit_id",
            table: "raw_material_brand_prices");

        migrationBuilder.DropForeignKey(
            name: "fk_raw_material_price_histories_units_of_measure_contents_unit",
            table: "raw_material_price_histories");

        migrationBuilder.DropForeignKey(
            name: "fk_raw_material_price_histories_units_of_measure_pack_unit_id",
            table: "raw_material_price_histories");

        migrationBuilder.DropIndex(
            name: "ix_raw_material_price_histories_contents_unit_id",
            table: "raw_material_price_histories");

        migrationBuilder.DropIndex(
            name: "ix_raw_material_price_histories_pack_unit_id",
            table: "raw_material_price_histories");

        migrationBuilder.DropIndex(
            name: "ix_raw_material_brand_prices_contents_unit_id",
            table: "raw_material_brand_prices");

        migrationBuilder.DropIndex(
            name: "ix_raw_material_brand_prices_pack_unit_id",
            table: "raw_material_brand_prices");

        migrationBuilder.DropColumn(
            name: "preferred_supplier",
            table: "raw_materials");

        migrationBuilder.DropColumn(
            name: "base_units_per_pack",
            table: "raw_material_price_histories");

        migrationBuilder.DropColumn(
            name: "contents_quantity",
            table: "raw_material_price_histories");

        migrationBuilder.DropColumn(
            name: "contents_unit_id",
            table: "raw_material_price_histories");

        migrationBuilder.DropColumn(
            name: "pack_unit_id",
            table: "raw_material_price_histories");

        migrationBuilder.DropColumn(
            name: "supplier",
            table: "raw_material_price_histories");

        migrationBuilder.DropColumn(
            name: "base_units_per_pack",
            table: "raw_material_brand_prices");

        migrationBuilder.DropColumn(
            name: "contents_quantity",
            table: "raw_material_brand_prices");

        migrationBuilder.DropColumn(
            name: "contents_unit_id",
            table: "raw_material_brand_prices");

        migrationBuilder.DropColumn(
            name: "pack_unit_id",
            table: "raw_material_brand_prices");

        migrationBuilder.DropColumn(
            name: "supplier",
            table: "raw_material_brand_prices");
    }
}
