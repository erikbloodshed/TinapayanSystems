using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanRMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261207005701_DropProductionBatches : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "production_batch_members");

        migrationBuilder.DropTable(
            name: "production_batches");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "production_batches",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                sub_recipe_id = table.Column<int>(type: "integer", nullable: false),
                multiplier = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_production_batches", x => x.id);
                table.UniqueConstraint("ak_production_batches_id_sub_recipe_id", x => new { x.id, x.sub_recipe_id });
                table.CheckConstraint("CK_ProductionBatches_Multiplier", "multiplier > 0");
                table.ForeignKey(
                    name: "fk_production_batches_sub_recipes_sub_recipe_id",
                    column: x => x.sub_recipe_id,
                    principalTable: "sub_recipes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "production_batch_members",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                production_batch_id = table.Column<int>(type: "integer", nullable: false),
                sub_recipe_id = table.Column<int>(type: "integer", nullable: false),
                made_ingredient_id = table.Column<int>(type: "integer", nullable: true),
                product_id = table.Column<int>(type: "integer", nullable: true),
                sort_order = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_production_batch_members", x => x.id);
                table.CheckConstraint("CK_ProductionBatchMembers_OneKind", "(product_id IS NULL) <> (made_ingredient_id IS NULL)");
                table.ForeignKey(
                    name: "fk_production_batch_members_production_batches_production_batc",
                    columns: x => new { x.production_batch_id, x.sub_recipe_id },
                    principalTable: "production_batches",
                    principalColumns: new[] { "id", "sub_recipe_id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_production_batch_members_products_product_id",
                    column: x => x.product_id,
                    principalTable: "products",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_production_batch_members_raw_materials_made_ingredient_id",
                    column: x => x.made_ingredient_id,
                    principalTable: "raw_materials",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_production_batch_members_made_ingredient_id",
            table: "production_batch_members",
            column: "made_ingredient_id");

        migrationBuilder.CreateIndex(
            name: "ix_production_batch_members_product_id",
            table: "production_batch_members",
            column: "product_id");

        migrationBuilder.CreateIndex(
            name: "ix_production_batch_members_production_batch_id_sub_recipe_id",
            table: "production_batch_members",
            columns: new[] { "production_batch_id", "sub_recipe_id" });

        migrationBuilder.CreateIndex(
            name: "ix_production_batch_members_sub_recipe_id_made_ingredient_id",
            table: "production_batch_members",
            columns: new[] { "sub_recipe_id", "made_ingredient_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_production_batch_members_sub_recipe_id_product_id",
            table: "production_batch_members",
            columns: new[] { "sub_recipe_id", "product_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_production_batches_name",
            table: "production_batches",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_production_batches_sub_recipe_id",
            table: "production_batches",
            column: "sub_recipe_id");
    }
}
