using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanSMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261208045946_ShopDateStyle : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "date_style",
            table: "sales_settings",
            type: "character varying(30)",
            maxLength: 30,
            nullable: false,
            defaultValue: "MonthDayYear");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "date_style",
            table: "sales_settings");
    }
}
