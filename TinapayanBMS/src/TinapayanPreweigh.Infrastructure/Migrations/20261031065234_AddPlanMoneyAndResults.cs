using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanPreweigh.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261031065234_AddPlanMoneyAndResults : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_saved_plans_rms_saved_plan_id",
            table: "saved_plans");

        migrationBuilder.DropColumn(
            name: "rms_saved_plan_id",
            table: "saved_plans");

        migrationBuilder.AddColumn<decimal>(
            name: "leftover_units",
            table: "saved_plan_lines",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "made_units",
            table: "saved_plan_lines",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "base_cost",
            table: "recipe_products",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<decimal>(
            name: "current_price",
            table: "recipe_products",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "has_costing",
            table: "recipe_products",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "includes_component_packaging",
            table: "recipe_products",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<decimal>(
            name: "selling_price",
            table: "recipe_products",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<decimal>(
            name: "vat_percent",
            table: "recipe_products",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<decimal>(
            name: "wastage_percent",
            table: "recipe_products",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.CreateTable(
            name: "recipe_materials",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                cost_per_base_unit = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                buy_unit = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive"),
                base_units_per_buy_unit = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                buy_unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recipe_materials", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "recipe_product_packaging",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                product_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                material_id = table.Column<int>(type: "integer", nullable: false),
                base_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recipe_product_packaging", x => x.id);
                table.ForeignKey(
                    name: "fk_recipe_product_packaging_recipe_products_product_id",
                    column: x => x.product_id,
                    principalTable: "recipe_products",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.AddCheckConstraint(
            name: "ck_saved_plan_lines_leftover_units",
            table: "saved_plan_lines",
            sql: "leftover_units IS NULL OR (made_units IS NOT NULL AND leftover_units >= 0 AND leftover_units <= made_units)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_saved_plan_lines_made_units",
            table: "saved_plan_lines",
            sql: "made_units IS NULL OR made_units >= 0");

        migrationBuilder.CreateIndex(
            name: "ix_recipe_product_packaging_product_id_sort_order",
            table: "recipe_product_packaging",
            columns: new[] { "product_id", "sort_order" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "recipe_materials");

        migrationBuilder.DropTable(
            name: "recipe_product_packaging");

        migrationBuilder.DropCheckConstraint(
            name: "ck_saved_plan_lines_leftover_units",
            table: "saved_plan_lines");

        migrationBuilder.DropCheckConstraint(
            name: "ck_saved_plan_lines_made_units",
            table: "saved_plan_lines");

        migrationBuilder.DropColumn(
            name: "leftover_units",
            table: "saved_plan_lines");

        migrationBuilder.DropColumn(
            name: "made_units",
            table: "saved_plan_lines");

        migrationBuilder.DropColumn(
            name: "base_cost",
            table: "recipe_products");

        migrationBuilder.DropColumn(
            name: "current_price",
            table: "recipe_products");

        migrationBuilder.DropColumn(
            name: "has_costing",
            table: "recipe_products");

        migrationBuilder.DropColumn(
            name: "includes_component_packaging",
            table: "recipe_products");

        migrationBuilder.DropColumn(
            name: "selling_price",
            table: "recipe_products");

        migrationBuilder.DropColumn(
            name: "vat_percent",
            table: "recipe_products");

        migrationBuilder.DropColumn(
            name: "wastage_percent",
            table: "recipe_products");

        migrationBuilder.AddColumn<int>(
            name: "rms_saved_plan_id",
            table: "saved_plans",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_saved_plans_rms_saved_plan_id",
            table: "saved_plans",
            column: "rms_saved_plan_id",
            unique: true);
    }
}
