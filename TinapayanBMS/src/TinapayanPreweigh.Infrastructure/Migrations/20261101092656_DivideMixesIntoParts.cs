using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanPreweigh.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261101092656_DivideMixesIntoParts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "group_assignments");

        migrationBuilder.CreateTable(
            name: "mix_line_parts",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                rms_sub_assembly_id = table.Column<int>(type: "integer", nullable: false),
                rms_ingredient_id = table.Column<int>(type: "integer", nullable: false),
                group_id = table.Column<int>(type: "integer", nullable: false),
                grams = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                cached_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_mix_line_parts", x => x.id);
                table.CheckConstraint("ck_mix_line_parts_grams", "grams IS NULL OR grams > 0");
                table.ForeignKey(
                    name: "fk_mix_line_parts_component_groups_group_id",
                    column: x => x.group_id,
                    principalTable: "component_groups",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_mix_line_parts_group_id",
            table: "mix_line_parts",
            column: "group_id");

        migrationBuilder.CreateIndex(
            name: "ix_mix_line_parts_line_group",
            table: "mix_line_parts",
            columns: new[] { "rms_sub_assembly_id", "rms_ingredient_id", "group_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_mix_line_parts_rest",
            table: "mix_line_parts",
            columns: new[] { "rms_sub_assembly_id", "rms_ingredient_id" },
            unique: true,
            filter: "grams IS NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "mix_line_parts");

        migrationBuilder.CreateTable(
            name: "group_assignments",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                group_id = table.Column<int>(type: "integer", nullable: false),
                cached_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "case_insensitive"),
                rms_category_id = table.Column<int>(type: "integer", nullable: true),
                rms_ingredient_id = table.Column<int>(type: "integer", nullable: true),
                rms_sub_assembly_id = table.Column<int>(type: "integer", nullable: true),
                scope = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_group_assignments", x => x.id);
                table.CheckConstraint("ck_group_assignments_scope_ids", "(scope = 'Category' AND rms_category_id IS NOT NULL AND rms_ingredient_id IS NULL AND rms_sub_assembly_id IS NULL)\nOR (scope = 'Ingredient' AND rms_category_id IS NULL AND rms_ingredient_id IS NOT NULL AND rms_sub_assembly_id IS NULL)\nOR (scope = 'MixLine' AND rms_category_id IS NULL AND rms_ingredient_id IS NOT NULL AND rms_sub_assembly_id IS NOT NULL)");
                table.ForeignKey(
                    name: "fk_group_assignments_component_groups_group_id",
                    column: x => x.group_id,
                    principalTable: "component_groups",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_group_assignments_category",
            table: "group_assignments",
            column: "rms_category_id",
            unique: true,
            filter: "scope = 'Category'");

        migrationBuilder.CreateIndex(
            name: "ix_group_assignments_group_id",
            table: "group_assignments",
            column: "group_id");

        migrationBuilder.CreateIndex(
            name: "ix_group_assignments_ingredient",
            table: "group_assignments",
            column: "rms_ingredient_id",
            unique: true,
            filter: "scope = 'Ingredient'");

        migrationBuilder.CreateIndex(
            name: "ix_group_assignments_mix_line",
            table: "group_assignments",
            columns: new[] { "rms_sub_assembly_id", "rms_ingredient_id" },
            unique: true,
            filter: "scope = 'MixLine'");
    }
}
