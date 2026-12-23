using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261223012031_SupplierPriceImportOrder : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "imported_after_line_id",
            table: "supplier_items",
            type: "integer",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "imported_after_line_id",
            table: "supplier_items");
    }
}
