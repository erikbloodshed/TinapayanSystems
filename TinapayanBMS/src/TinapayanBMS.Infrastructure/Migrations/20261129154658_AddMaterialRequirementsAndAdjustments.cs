using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanBMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261129154658_AddMaterialRequirementsAndAdjustments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "material_requirements",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                saved_plan_id = table.Column<int>(type: "integer", nullable: false),
                schedule_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                schedule_revision = table.Column<int>(type: "integer", nullable: false),
                production_day = table.Column<DateOnly>(type: "date", nullable: false),
                computed_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                computed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                pre_weigh_counted_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                pre_weigh_counted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                primary_counted_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                primary_counted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_material_requirements", x => x.id);
                table.ForeignKey(
                    name: "fk_material_requirements_saved_plans_saved_plan_id",
                    column: x => x.saved_plan_id,
                    principalTable: "saved_plans",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stock_adjustments",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                raised_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                raised_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                location_id = table.Column<int>(type: "integer", nullable: false),
                rms_material_id = table.Column<int>(type: "integer", nullable: false),
                material_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                lot = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false, collation: "case_insensitive"),
                expiry = table.Column<DateOnly>(type: "date", nullable: false),
                card_grams = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                counted_grams = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                cause = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                investigated_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                investigated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                approved = table.Column<bool>(type: "boolean", nullable: true),
                decided_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                decided_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                posted_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                posted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_adjustments", x => x.id);
                table.CheckConstraint("ck_stock_adjustments_counted", "counted_grams >= 0");
                table.ForeignKey(
                    name: "fk_stock_adjustments_stock_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "stock_locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "material_requirement_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                material_requirement_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                rms_material_id = table.Column<int>(type: "integer", nullable: false),
                material_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                kits = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                required_grams = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                pre_weigh_counted = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                pre_weigh_card = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                primary_counted = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                primary_card = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_material_requirement_lines", x => x.id);
                table.CheckConstraint("ck_material_requirement_lines_counts", "(pre_weigh_counted IS NULL OR pre_weigh_counted >= 0) AND (primary_counted IS NULL OR primary_counted >= 0)");
                table.CheckConstraint("ck_material_requirement_lines_required", "required_grams > 0");
                table.ForeignKey(
                    name: "fk_material_requirement_lines_material_requirements_material_r",
                    column: x => x.material_requirement_id,
                    principalTable: "material_requirements",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_material_requirement_lines_material_requirement_id",
            table: "material_requirement_lines",
            column: "material_requirement_id");

        migrationBuilder.CreateIndex(
            name: "ix_material_requirements_number",
            table: "material_requirements",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_material_requirements_saved_plan_id_schedule_revision",
            table: "material_requirements",
            columns: new[] { "saved_plan_id", "schedule_revision" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_stock_adjustments_location_id",
            table: "stock_adjustments",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_adjustments_number",
            table: "stock_adjustments",
            column: "number",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "material_requirement_lines");

        migrationBuilder.DropTable(
            name: "stock_adjustments");

        migrationBuilder.DropTable(
            name: "material_requirements");
    }
}
