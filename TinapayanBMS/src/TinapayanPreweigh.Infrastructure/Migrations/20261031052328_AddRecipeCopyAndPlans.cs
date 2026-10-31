using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanPreweigh.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261031052328_AddRecipeCopyAndPlans : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "recipe_bom_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ingredient_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                component_ingredient_id = table.Column<int>(type: "integer", nullable: false),
                grams = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                is_add_in = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recipe_bom_lines", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "recipe_categories",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recipe_categories", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "recipe_ingredients",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                category_id = table.Column<int>(type: "integer", nullable: false),
                category_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                weight_loss_percent = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                linked_to_id = table.Column<int>(type: "integer", nullable: true),
                weight_share_percent = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                sub_assembly_id = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recipe_ingredients", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "recipe_mixes",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                role_id = table.Column<int>(type: "integer", nullable: false),
                role_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                role_sort_order = table.Column<int>(type: "integer", nullable: false),
                batch_weight = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                owner_product = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recipe_mixes", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "recipe_products",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                category = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive"),
                stage = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false, collation: "case_insensitive"),
                is_composite = table.Column<bool>(type: "boolean", nullable: false),
                quantity_required = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recipe_products", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "recipe_sync",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                synced_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                mix_count = table.Column<int>(type: "integer", nullable: false),
                ingredient_count = table.Column<int>(type: "integer", nullable: false),
                product_count = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recipe_sync", x => x.id);
                table.CheckConstraint("ck_recipe_sync_one_row", "id = 1");
            });

        migrationBuilder.CreateTable(
            name: "saved_plans",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                saved_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                make_on = table.Column<DateOnly>(type: "date", nullable: true),
                half_batches = table.Column<bool>(type: "boolean", nullable: false),
                rms_saved_plan_id = table.Column<int>(type: "integer", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_saved_plans", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "recipe_mix_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                mix_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                ingredient_id = table.Column<int>(type: "integer", nullable: false),
                ingredient_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                grams = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                is_formula_base = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recipe_mix_lines", x => x.id);
                table.ForeignKey(
                    name: "fk_recipe_mix_lines_recipe_mixes_mix_id",
                    column: x => x.mix_id,
                    principalTable: "recipe_mixes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "recipe_product_components",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                product_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                component_product_id = table.Column<int>(type: "integer", nullable: false),
                quantity = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recipe_product_components", x => x.id);
                table.ForeignKey(
                    name: "fk_recipe_product_components_recipe_products_product_id",
                    column: x => x.product_id,
                    principalTable: "recipe_products",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "recipe_sections",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                product_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                sub_assembly_id = table.Column<int>(type: "integer", nullable: false),
                section_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                linked_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive"),
                role_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                authored_field = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                authored_value = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recipe_sections", x => x.id);
                table.ForeignKey(
                    name: "fk_recipe_sections_recipe_products_product_id",
                    column: x => x.product_id,
                    principalTable: "recipe_products",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "saved_plan_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                saved_plan_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                product_id = table.Column<int>(type: "integer", nullable: false),
                product_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                units = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_saved_plan_lines", x => x.id);
                table.CheckConstraint("ck_saved_plan_lines_units", "units > 0");
                table.ForeignKey(
                    name: "fk_saved_plan_lines_saved_plans_saved_plan_id",
                    column: x => x.saved_plan_id,
                    principalTable: "saved_plans",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "recipe_section_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                section_id = table.Column<int>(type: "integer", nullable: false),
                is_add_in = table.Column<bool>(type: "boolean", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                ingredient_id = table.Column<int>(type: "integer", nullable: false),
                ingredient_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                grams = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recipe_section_lines", x => x.id);
                table.ForeignKey(
                    name: "fk_recipe_section_lines_recipe_sections_section_id",
                    column: x => x.section_id,
                    principalTable: "recipe_sections",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_recipe_bom_lines_ingredient_id_sort_order",
            table: "recipe_bom_lines",
            columns: new[] { "ingredient_id", "sort_order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_recipe_mix_lines_mix_id_sort_order",
            table: "recipe_mix_lines",
            columns: new[] { "mix_id", "sort_order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_recipe_product_components_product_id_sort_order",
            table: "recipe_product_components",
            columns: new[] { "product_id", "sort_order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_recipe_section_lines_section_id_is_add_in_sort_order",
            table: "recipe_section_lines",
            columns: new[] { "section_id", "is_add_in", "sort_order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_recipe_sections_product_id_sort_order",
            table: "recipe_sections",
            columns: new[] { "product_id", "sort_order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_saved_plan_lines_saved_plan_id_sort_order",
            table: "saved_plan_lines",
            columns: new[] { "saved_plan_id", "sort_order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_saved_plans_rms_saved_plan_id",
            table: "saved_plans",
            column: "rms_saved_plan_id",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "recipe_bom_lines");

        migrationBuilder.DropTable(
            name: "recipe_categories");

        migrationBuilder.DropTable(
            name: "recipe_ingredients");

        migrationBuilder.DropTable(
            name: "recipe_mix_lines");

        migrationBuilder.DropTable(
            name: "recipe_product_components");

        migrationBuilder.DropTable(
            name: "recipe_section_lines");

        migrationBuilder.DropTable(
            name: "recipe_sync");

        migrationBuilder.DropTable(
            name: "saved_plan_lines");

        migrationBuilder.DropTable(
            name: "recipe_mixes");

        migrationBuilder.DropTable(
            name: "recipe_sections");

        migrationBuilder.DropTable(
            name: "saved_plans");

        migrationBuilder.DropTable(
            name: "recipe_products");
    }
}
