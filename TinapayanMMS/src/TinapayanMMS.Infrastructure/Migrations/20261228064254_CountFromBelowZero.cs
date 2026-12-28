using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261228064254_CountFromBelowZero : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_CountSheetLines_Quantities",
            table: "count_sheet_lines");

        migrationBuilder.AddCheckConstraint(
            name: "CK_CountSheetLines_Quantities",
            table: "count_sheet_lines",
            sql: "counted IS NULL OR counted >= 0");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_CountSheetLines_Quantities",
            table: "count_sheet_lines");

        migrationBuilder.AddCheckConstraint(
            name: "CK_CountSheetLines_Quantities",
            table: "count_sheet_lines",
            sql: "(snapshot IS NULL OR snapshot >= 0) AND (counted IS NULL OR counted >= 0)");
    }
}
