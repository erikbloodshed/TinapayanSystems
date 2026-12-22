using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261222150148_SupplierPricesOnly : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Written by hand, as docs/adr/0042 first allowed (docs/adr/0052): a price kept per the supplier's own pack is made one
        // of the item's purchasing unit, or its standard unit with none, before the pack's size goes. It's the same price, so
        // it keeps its day.
        migrationBuilder.Sql(
            """
            UPDATE supplier_items s
               SET last_price = ROUND(s.last_price * COALESCE(i.purchasing_factor, 1) / s.pack_factor, 4)
              FROM items i
             WHERE i.id = s.item_id AND s.pack_factor IS NOT NULL AND s.last_price IS NOT NULL;
            """);

        migrationBuilder.DropForeignKey(
            name: "fk_supplier_items_units_of_measure_pack_unit_id",
            table: "supplier_items");

        migrationBuilder.DropIndex(
            name: "ix_supplier_items_pack_unit_id",
            table: "supplier_items");

        migrationBuilder.DropCheckConstraint(
            name: "CK_SupplierItems_Pack",
            table: "supplier_items");

        migrationBuilder.DropColumn(
            name: "lead_time_days",
            table: "supplier_items");

        migrationBuilder.DropColumn(
            name: "pack_factor",
            table: "supplier_items");

        migrationBuilder.DropColumn(
            name: "pack_unit_id",
            table: "supplier_items");

        migrationBuilder.DropColumn(
            name: "supplier_code",
            table: "supplier_items");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "lead_time_days",
            table: "supplier_items",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "pack_factor",
            table: "supplier_items",
            type: "numeric(18,6)",
            precision: 18,
            scale: 6,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "pack_unit_id",
            table: "supplier_items",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "supplier_code",
            table: "supplier_items",
            type: "character varying(50)",
            maxLength: 50,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.CreateIndex(
            name: "ix_supplier_items_pack_unit_id",
            table: "supplier_items",
            column: "pack_unit_id");

        migrationBuilder.AddCheckConstraint(
            name: "CK_SupplierItems_Pack",
            table: "supplier_items",
            sql: "(pack_unit_id IS NULL) = (pack_factor IS NULL) AND (pack_factor IS NULL OR pack_factor > 0)");

        migrationBuilder.AddForeignKey(
            name: "fk_supplier_items_units_of_measure_pack_unit_id",
            table: "supplier_items",
            column: "pack_unit_id",
            principalTable: "units_of_measure",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }
}
