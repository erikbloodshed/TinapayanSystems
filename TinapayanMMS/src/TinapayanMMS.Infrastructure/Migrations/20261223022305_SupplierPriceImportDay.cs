using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261223022305_SupplierPriceImportDay : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "imported_priced_on",
            table: "supplier_items",
            type: "date",
            nullable: true);

        // An imported price that is still the last keeps the day it's shown as of, which importing it again left; one a delivery said
        // since has only the import's own.
        migrationBuilder.Sql(
            """
            UPDATE supplier_items
            SET imported_priced_on = CASE WHEN last_price = imported_price AND priced_on <= imported_on THEN priced_on ELSE imported_on END
            WHERE imported_price IS NOT NULL;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "imported_priced_on",
            table: "supplier_items");
    }
}
