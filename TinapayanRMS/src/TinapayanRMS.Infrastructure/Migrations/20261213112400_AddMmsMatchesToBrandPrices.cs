using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanRMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261213112400_AddMmsMatchesToBrandPrices : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "mms_item_id",
            table: "raw_material_brand_prices",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "mms_name",
            table: "raw_material_brand_prices",
            type: "character varying(210)",
            maxLength: 210,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<int>(
            name: "mms_supplier_id",
            table: "raw_material_brand_prices",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "mms_unit_size",
            table: "raw_material_brand_prices",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "takes_mms_price",
            table: "raw_material_brand_prices",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "ix_raw_material_brand_prices_mms_item_id",
            table: "raw_material_brand_prices",
            column: "mms_item_id");

        migrationBuilder.AddCheckConstraint(
            name: "CK_RawMaterialBrandPrices_Mms",
            table: "raw_material_brand_prices",
            sql: "(mms_item_id IS NULL AND mms_supplier_id IS NULL AND mms_unit_size IS NULL AND NOT takes_mms_price) OR (mms_item_id IS NOT NULL AND mms_supplier_id IS NOT NULL AND mms_unit_size > 0)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_raw_material_brand_prices_mms_item_id",
            table: "raw_material_brand_prices");

        migrationBuilder.DropCheckConstraint(
            name: "CK_RawMaterialBrandPrices_Mms",
            table: "raw_material_brand_prices");

        migrationBuilder.DropColumn(
            name: "mms_item_id",
            table: "raw_material_brand_prices");

        migrationBuilder.DropColumn(
            name: "mms_name",
            table: "raw_material_brand_prices");

        migrationBuilder.DropColumn(
            name: "mms_supplier_id",
            table: "raw_material_brand_prices");

        migrationBuilder.DropColumn(
            name: "mms_unit_size",
            table: "raw_material_brand_prices");

        migrationBuilder.DropColumn(
            name: "takes_mms_price",
            table: "raw_material_brand_prices");
    }
}
