using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261215141500_DayAndReasonOnAnOrdersTabRows : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "reason",
            table: "supplier_return_lines",
            type: "character varying(300)",
            maxLength: 300,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<DateOnly>(
            name: "returned_on",
            table: "supplier_return_lines",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "received_on",
            table: "receipt_lines",
            type: "date",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "reason",
            table: "supplier_return_lines");

        migrationBuilder.DropColumn(
            name: "returned_on",
            table: "supplier_return_lines");

        migrationBuilder.DropColumn(
            name: "received_on",
            table: "receipt_lines");
    }
}
