using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanRMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20270101135512_BusinessNameAndAddress : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "shop_name",
            table: "print_settings",
            newName: "business_name");

        migrationBuilder.RenameColumn(
            name: "shop_address",
            table: "print_settings",
            newName: "business_address");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "business_name",
            table: "print_settings",
            newName: "shop_name");

        migrationBuilder.RenameColumn(
            name: "business_address",
            table: "print_settings",
            newName: "shop_address");
    }
}
