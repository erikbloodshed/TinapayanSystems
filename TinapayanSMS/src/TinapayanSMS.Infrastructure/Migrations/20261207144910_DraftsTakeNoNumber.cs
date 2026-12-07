using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanSMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261207144910_DraftsTakeNoNumber : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "number",
            table: "sales_orders",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true,
            collation: "case_insensitive",
            oldClrType: typeof(string),
            oldType: "character varying(20)",
            oldMaxLength: 20,
            oldCollation: "case_insensitive");

        migrationBuilder.AddCheckConstraint(
            name: "ck_sales_orders_number",
            table: "sales_orders",
            sql: "status = 'Draft' OR number IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_sales_orders_number",
            table: "sales_orders");

        migrationBuilder.AlterColumn<string>(
            name: "number",
            table: "sales_orders",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "",
            collation: "case_insensitive",
            oldClrType: typeof(string),
            oldType: "character varying(20)",
            oldMaxLength: 20,
            oldNullable: true,
            oldCollation: "case_insensitive");
    }
}
