using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261222164536_SupplierPricesPaid : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // A price is what's paid, any VAT in it (docs/adr/0053): one that was without VAT has it put in, at its supplier's rate, or
        // the shop's first where they have none. One that didn't say went by their scheme, in use or
        // not, as the price list told it. It can't be taken out again by Down.
        migrationBuilder.Sql(
            """
            UPDATE supplier_items AS e
            SET last_price = ROUND(e.last_price * (100 + r.rate) / 100, 4)
            FROM suppliers AS s
            LEFT JOIN taxing_schemes AS own ON own.id = s.taxing_scheme_id AND own.rate > 0
            CROSS JOIN LATERAL (
                SELECT COALESCE(own.rate, (SELECT t.rate FROM taxing_schemes AS t WHERE t.is_active AND t.rate > 0 ORDER BY t.id LIMIT 1)) AS rate) AS r
            WHERE s.id = e.supplier_id AND e.last_price IS NOT NULL AND r.rate IS NOT NULL
                AND (e.vat_type = 'Exclusive' OR (e.vat_type IS NULL AND own.id IS NOT NULL));
            """);

        migrationBuilder.DropColumn(
            name: "vat_type",
            table: "supplier_items");

        migrationBuilder.AddColumn<DateOnly>(
            name: "imported_on",
            table: "supplier_items",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "imported_price",
            table: "supplier_items",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        // Nothing says which of them came and which were imported: kept as imported, so none goes with a delivery taken off; one
        // with no price too, as an import of a supplier with none is.
        migrationBuilder.Sql("UPDATE supplier_items SET imported_price = last_price, imported_on = CASE WHEN last_price IS NULL THEN CURRENT_DATE ELSE priced_on END;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "imported_on",
            table: "supplier_items");

        migrationBuilder.DropColumn(
            name: "imported_price",
            table: "supplier_items");

        migrationBuilder.AddColumn<string>(
            name: "vat_type",
            table: "supplier_items",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);
    }
}
