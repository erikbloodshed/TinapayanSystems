using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanSMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261208064044_ProductionCounts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "production_counts",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                product_id = table.Column<int>(type: "integer", nullable: false),
                unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                produced = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                changed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_production_counts", x => x.id);
                table.ForeignKey(
                    name: "fk_production_counts_products_product_id",
                    column: x => x.product_id,
                    principalTable: "products",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_production_counts_day_product_id_unit",
            table: "production_counts",
            columns: new[] { "day", "product_id", "unit" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_production_counts_product_id",
            table: "production_counts",
            column: "product_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "production_counts");
    }
}
