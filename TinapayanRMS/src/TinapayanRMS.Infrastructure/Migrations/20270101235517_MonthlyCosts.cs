using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanRMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20270101235517_MonthlyCosts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "monthly_costs",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                month = table.Column<DateOnly>(type: "date", nullable: false),
                is_included = table.Column<bool>(type: "boolean", nullable: false),
                ingredients_used = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                labor_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                overhead_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                administrative_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_monthly_costs", x => x.id);
                table.CheckConstraint("CK_MonthlyCosts_Amounts", "(ingredients_used IS NULL OR ingredients_used >= 0) AND (labor_cost IS NULL OR labor_cost >= 0) AND (overhead_cost IS NULL OR overhead_cost >= 0) AND (administrative_cost IS NULL OR administrative_cost >= 0)");
                table.CheckConstraint("CK_MonthlyCosts_Included", "NOT is_included OR (ingredients_used IS NOT NULL AND ingredients_used > 0 AND labor_cost IS NOT NULL AND overhead_cost IS NOT NULL AND administrative_cost IS NOT NULL)");
                table.CheckConstraint("CK_MonthlyCosts_Month", "EXTRACT(DAY FROM month) = 1");
            });

        migrationBuilder.CreateIndex(
            name: "ix_monthly_costs_month",
            table: "monthly_costs",
            column: "month",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "monthly_costs");
    }
}
