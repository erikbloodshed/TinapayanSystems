using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace TinapayanPreweigh.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261030232405_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:CollationDefinition:case_insensitive", "und-u-ks-level2,und-u-ks-level2,icu,False")
            .Annotation("Npgsql:CollationSchemasResolved", true);

        migrationBuilder.CreateTable(
            name: "component_groups",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                use_by_hours = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_component_groups", x => x.id);
                table.CheckConstraint("ck_component_groups_use_by_hours", "use_by_hours IS NULL OR use_by_hours > 0");
            });

        migrationBuilder.CreateTable(
            name: "prep_sessions",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                prepared_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                source_description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "case_insensitive"),
                for_date = table.Column<DateOnly>(type: "date", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_prep_sessions", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "group_assignments",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                scope = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                rms_category_id = table.Column<int>(type: "integer", nullable: true),
                rms_ingredient_id = table.Column<int>(type: "integer", nullable: true),
                rms_sub_assembly_id = table.Column<int>(type: "integer", nullable: true),
                group_id = table.Column<int>(type: "integer", nullable: false),
                cached_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "case_insensitive")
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

        migrationBuilder.CreateTable(
            name: "packs",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                prep_session_id = table.Column<int>(type: "integer", nullable: false),
                rms_sub_assembly_id = table.Column<int>(type: "integer", nullable: true),
                mix_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                role_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                batch_number = table.Column<int>(type: "integer", nullable: false),
                batch_fraction = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                group_id = table.Column<int>(type: "integer", nullable: true),
                group_name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                total_grams = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                prepared_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                use_by = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                closed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                discard_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive"),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_packs", x => x.id);
                table.CheckConstraint("ck_packs_batch_fraction", "batch_fraction > 0 AND batch_fraction <= 1");
                table.CheckConstraint("ck_packs_batch_number", "batch_number > 0");
                table.CheckConstraint("ck_packs_closed_at", "(status = 'OnHand') = (closed_at IS NULL)");
                table.CheckConstraint("ck_packs_discard_reason", "(status = 'Discarded') = (discard_reason IS NOT NULL)");
                table.ForeignKey(
                    name: "fk_packs_component_groups_group_id",
                    column: x => x.group_id,
                    principalTable: "component_groups",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_packs_prep_sessions_prep_session_id",
                    column: x => x.prep_session_id,
                    principalTable: "prep_sessions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "pack_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                pack_id = table.Column<int>(type: "integer", nullable: false),
                rms_ingredient_id = table.Column<int>(type: "integer", nullable: false),
                ingredient_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                grams = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_pack_lines", x => x.id);
                table.CheckConstraint("ck_pack_lines_grams", "grams > 0");
                table.ForeignKey(
                    name: "fk_pack_lines_packs_pack_id",
                    column: x => x.pack_id,
                    principalTable: "packs",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            table: "component_groups",
            columns: new[] { "id", "name", "sort_order", "use_by_hours" },
            values: new object[,]
            {
                { 1, "Main", 1, null },
                { 2, "Dry", 2, null },
                { 3, "Wet", 3, null }
            });

        migrationBuilder.CreateIndex(
            name: "ix_component_groups_name",
            table: "component_groups",
            column: "name",
            unique: true);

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

        migrationBuilder.CreateIndex(
            name: "ix_pack_lines_pack_id",
            table: "pack_lines",
            column: "pack_id");

        migrationBuilder.CreateIndex(
            name: "ix_packs_group_id",
            table: "packs",
            column: "group_id");

        migrationBuilder.CreateIndex(
            name: "ix_packs_prep_session_id",
            table: "packs",
            column: "prep_session_id");

        migrationBuilder.CreateIndex(
            name: "ix_packs_status",
            table: "packs",
            column: "status");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "group_assignments");

        migrationBuilder.DropTable(
            name: "pack_lines");

        migrationBuilder.DropTable(
            name: "packs");

        migrationBuilder.DropTable(
            name: "component_groups");

        migrationBuilder.DropTable(
            name: "prep_sessions");

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:CollationDefinition:case_insensitive", "und-u-ks-level2,und-u-ks-level2,icu,False")
            .OldAnnotation("Npgsql:CollationSchemasResolved", true);
    }
}
