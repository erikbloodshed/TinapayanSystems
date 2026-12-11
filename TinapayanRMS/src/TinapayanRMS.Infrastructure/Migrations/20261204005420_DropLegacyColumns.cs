using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanRMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261204005420_DropLegacyColumns : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_raw_material_brand_prices_raw_material_units_unit_id",
            table: "raw_material_brand_prices");

        migrationBuilder.DropForeignKey(
            name: "fk_raw_material_price_histories_raw_material_units_unit_id",
            table: "raw_material_price_histories");

        migrationBuilder.DropTable(
            name: "raw_material_units");

        migrationBuilder.DropIndex(
            name: "ix_raw_material_price_histories_unit_id",
            table: "raw_material_price_histories");

        migrationBuilder.DropIndex(
            name: "ix_raw_material_brand_prices_unit_id",
            table: "raw_material_brand_prices");

        migrationBuilder.DropColumn(
            name: "unit_id",
            table: "sub_assembly_packaging_lines");

        migrationBuilder.DropColumn(
            name: "preferred_supplier",
            table: "raw_materials");

        migrationBuilder.DropColumn(
            name: "supplier",
            table: "raw_material_price_histories");

        migrationBuilder.DropColumn(
            name: "unit_id",
            table: "raw_material_price_histories");

        migrationBuilder.DropColumn(
            name: "supplier",
            table: "raw_material_brand_prices");

        migrationBuilder.DropColumn(
            name: "unit_id",
            table: "raw_material_brand_prices");

        migrationBuilder.DropColumn(
            name: "unit_id",
            table: "packaging_lines");

        migrationBuilder.AddCheckConstraint(
            name: "CK_RawMaterialPriceHistories_BaseUnitsPerPack",
            table: "raw_material_price_histories",
            sql: "base_units_per_pack > 0");

        migrationBuilder.AddCheckConstraint(
            name: "CK_RawMaterialPriceHistories_ContentsQuantity",
            table: "raw_material_price_histories",
            sql: "contents_quantity > 0");

        migrationBuilder.AddCheckConstraint(
            name: "CK_RawMaterialBrandPrices_BaseUnitsPerPack",
            table: "raw_material_brand_prices",
            sql: "base_units_per_pack > 0");

        migrationBuilder.AddCheckConstraint(
            name: "CK_RawMaterialBrandPrices_ContentsQuantity",
            table: "raw_material_brand_prices",
            sql: "contents_quantity > 0");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_RawMaterialPriceHistories_BaseUnitsPerPack",
            table: "raw_material_price_histories");

        migrationBuilder.DropCheckConstraint(
            name: "CK_RawMaterialPriceHistories_ContentsQuantity",
            table: "raw_material_price_histories");

        migrationBuilder.DropCheckConstraint(
            name: "CK_RawMaterialBrandPrices_BaseUnitsPerPack",
            table: "raw_material_brand_prices");

        migrationBuilder.DropCheckConstraint(
            name: "CK_RawMaterialBrandPrices_ContentsQuantity",
            table: "raw_material_brand_prices");

        migrationBuilder.AddColumn<int>(
            name: "unit_id",
            table: "sub_assembly_packaging_lines",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "preferred_supplier",
            table: "raw_materials",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<string>(
            name: "supplier",
            table: "raw_material_price_histories",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<int>(
            name: "unit_id",
            table: "raw_material_price_histories",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "supplier",
            table: "raw_material_brand_prices",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<int>(
            name: "unit_id",
            table: "raw_material_brand_prices",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "unit_id",
            table: "packaging_lines",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "raw_material_units",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                raw_material_id = table.Column<int>(type: "integer", nullable: false),
                unit_of_measure_id = table.Column<int>(type: "integer", nullable: false),
                base_units_per_unit = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_raw_material_units", x => x.id);
                table.CheckConstraint("CK_RawMaterialUnits_BaseUnitsPerUnit", "base_units_per_unit > 0");
                table.ForeignKey(
                    name: "fk_raw_material_units_raw_materials_raw_material_id",
                    column: x => x.raw_material_id,
                    principalTable: "raw_materials",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_raw_material_units_units_of_measure_unit_of_measure_id",
                    column: x => x.unit_of_measure_id,
                    principalTable: "units_of_measure",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_raw_material_price_histories_unit_id",
            table: "raw_material_price_histories",
            column: "unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_raw_material_brand_prices_unit_id",
            table: "raw_material_brand_prices",
            column: "unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_raw_material_units_raw_material_id_unit_of_measure_id",
            table: "raw_material_units",
            columns: new[] { "raw_material_id", "unit_of_measure_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_raw_material_units_unit_of_measure_id",
            table: "raw_material_units",
            column: "unit_of_measure_id");

        migrationBuilder.AddForeignKey(
            name: "fk_raw_material_brand_prices_raw_material_units_unit_id",
            table: "raw_material_brand_prices",
            column: "unit_id",
            principalTable: "raw_material_units",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_raw_material_price_histories_raw_material_units_unit_id",
            table: "raw_material_price_histories",
            column: "unit_id",
            principalTable: "raw_material_units",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }
}
