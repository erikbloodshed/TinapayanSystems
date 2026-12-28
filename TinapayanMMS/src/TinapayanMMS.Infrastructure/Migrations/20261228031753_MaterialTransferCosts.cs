using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261228031753_MaterialTransferCosts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "settled_cost_factor",
            table: "issued_lines",
            type: "numeric(18,6)",
            precision: 18,
            scale: 6,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "settled_unit_cost",
            table: "issued_lines",
            type: "numeric(18,6)",
            precision: 18,
            scale: 6,
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_IssuedLines_Cost",
            table: "issued_lines",
            sql: "(settled_unit_cost IS NULL) = (settled_cost_factor IS NULL) AND (settled_unit_cost IS NULL OR settled_unit_cost >= 0 AND settled_cost_factor > 0)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_IssuedLines_Cost",
            table: "issued_lines");

        migrationBuilder.DropColumn(
            name: "settled_cost_factor",
            table: "issued_lines");

        migrationBuilder.DropColumn(
            name: "settled_unit_cost",
            table: "issued_lines");
    }
}
