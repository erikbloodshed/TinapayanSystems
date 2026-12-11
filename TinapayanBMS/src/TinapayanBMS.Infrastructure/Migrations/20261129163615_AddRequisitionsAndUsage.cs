using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanBMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261129163615_AddRequisitionsAndUsage : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "pack_line_id",
            table: "stock_movements",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "material_requisitions",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                saved_plan_id = table.Column<int>(type: "integer", nullable: false),
                schedule_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                schedule_revision = table.Column<int>(type: "integer", nullable: false),
                production_day = table.Column<DateOnly>(type: "date", nullable: false),
                shift = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true, collation: "case_insensitive"),
                sheet_numbers = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, collation: "case_insensitive"),
                requested_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                requested_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                released_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                released_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                counted_in_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                counted_in_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_material_requisitions", x => x.id);
                table.ForeignKey(
                    name: "fk_material_requisitions_saved_plans_saved_plan_id",
                    column: x => x.saved_plan_id,
                    principalTable: "saved_plans",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "material_requisition_line",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                material_requisition_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                rms_material_id = table.Column<int>(type: "integer", nullable: false),
                material_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                kits = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                needed_grams = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                from_pre_weigh_grams = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                to_transfer_grams = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_material_requisition_line", x => x.id);
                table.CheckConstraint("ck_material_requisition_lines_grams", "needed_grams > 0 AND from_pre_weigh_grams >= 0 AND to_transfer_grams >= 0");
                table.ForeignKey(
                    name: "fk_material_requisition_line_material_requisitions_material_re",
                    column: x => x.material_requisition_id,
                    principalTable: "material_requisitions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "material_requisition_release",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                material_requisition_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                rms_material_id = table.Column<int>(type: "integer", nullable: false),
                material_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                location_id = table.Column<int>(type: "integer", nullable: false),
                location_name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false, collation: "case_insensitive"),
                lot = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false, collation: "case_insensitive"),
                expiry = table.Column<DateOnly>(type: "date", nullable: false),
                released_grams = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                counted_in_grams = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_material_requisition_release", x => x.id);
                table.CheckConstraint("ck_material_requisition_releases_grams", "released_grams > 0 AND (counted_in_grams IS NULL OR (counted_in_grams >= 0 AND counted_in_grams <= released_grams))");
                table.ForeignKey(
                    name: "fk_material_requisition_release_material_requisitions_material",
                    column: x => x.material_requisition_id,
                    principalTable: "material_requisitions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_material_requisition_release_stock_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "stock_locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_stock_movements_pack_line_id",
            table: "stock_movements",
            column: "pack_line_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_material_requisition_line_material_requisition_id",
            table: "material_requisition_line",
            column: "material_requisition_id");

        migrationBuilder.CreateIndex(
            name: "ix_material_requisition_release_location_id",
            table: "material_requisition_release",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_material_requisition_release_material_requisition_id",
            table: "material_requisition_release",
            column: "material_requisition_id");

        migrationBuilder.CreateIndex(
            name: "ix_material_requisitions_number",
            table: "material_requisitions",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_material_requisitions_saved_plan_id_schedule_revision",
            table: "material_requisitions",
            columns: new[] { "saved_plan_id", "schedule_revision" },
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "fk_stock_movements_pack_lines_pack_line_id",
            table: "stock_movements",
            column: "pack_line_id",
            principalTable: "pack_lines",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_stock_movements_pack_lines_pack_line_id",
            table: "stock_movements");

        migrationBuilder.DropTable(
            name: "material_requisition_line");

        migrationBuilder.DropTable(
            name: "material_requisition_release");

        migrationBuilder.DropTable(
            name: "material_requisitions");

        migrationBuilder.DropIndex(
            name: "ix_stock_movements_pack_line_id",
            table: "stock_movements");

        migrationBuilder.DropColumn(
            name: "pack_line_id",
            table: "stock_movements");
    }
}
