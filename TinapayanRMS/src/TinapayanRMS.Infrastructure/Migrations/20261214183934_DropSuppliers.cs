using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanRMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261214183934_DropSuppliers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_raw_material_brand_prices_suppliers_supplier_id",
            table: "raw_material_brand_prices");

        migrationBuilder.DropForeignKey(
            name: "fk_raw_material_price_histories_suppliers_supplier_id",
            table: "raw_material_price_histories");

        migrationBuilder.DropForeignKey(
            name: "fk_raw_materials_suppliers_preferred_supplier_id",
            table: "raw_materials");

        migrationBuilder.DropTable(
            name: "suppliers");

        migrationBuilder.DropIndex(
            name: "ix_raw_materials_preferred_supplier_id",
            table: "raw_materials");

        migrationBuilder.DropIndex(
            name: "ix_raw_material_price_histories_supplier_id",
            table: "raw_material_price_histories");

        migrationBuilder.DropIndex(
            name: "ix_raw_material_brand_prices_supplier_id",
            table: "raw_material_brand_prices");

        migrationBuilder.DropColumn(
            name: "preferred_supplier_id",
            table: "raw_materials");

        migrationBuilder.DropColumn(
            name: "supplier_id",
            table: "raw_material_price_histories");

        migrationBuilder.DropColumn(
            name: "supplier_id",
            table: "raw_material_brand_prices");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "preferred_supplier_id",
            table: "raw_materials",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "supplier_id",
            table: "raw_material_price_histories",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "supplier_id",
            table: "raw_material_brand_prices",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "suppliers",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_suppliers", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_raw_materials_preferred_supplier_id",
            table: "raw_materials",
            column: "preferred_supplier_id");

        migrationBuilder.CreateIndex(
            name: "ix_raw_material_price_histories_supplier_id",
            table: "raw_material_price_histories",
            column: "supplier_id");

        migrationBuilder.CreateIndex(
            name: "ix_raw_material_brand_prices_supplier_id",
            table: "raw_material_brand_prices",
            column: "supplier_id");

        migrationBuilder.CreateIndex(
            name: "ix_suppliers_name",
            table: "suppliers",
            column: "name",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "fk_raw_material_brand_prices_suppliers_supplier_id",
            table: "raw_material_brand_prices",
            column: "supplier_id",
            principalTable: "suppliers",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_raw_material_price_histories_suppliers_supplier_id",
            table: "raw_material_price_histories",
            column: "supplier_id",
            principalTable: "suppliers",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_raw_materials_suppliers_preferred_supplier_id",
            table: "raw_materials",
            column: "preferred_supplier_id",
            principalTable: "suppliers",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }
}
