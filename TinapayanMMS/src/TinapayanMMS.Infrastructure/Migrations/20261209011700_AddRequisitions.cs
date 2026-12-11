using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261209011700_AddRequisitions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "requisitions",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "case_insensitive"),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                requested_on = table.Column<DateOnly>(type: "date", nullable: false),
                needed_on = table.Column<DateOnly>(type: "date", nullable: false),
                job_order = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                issue_from_location_id = table.Column<int>(type: "integer", nullable: false),
                remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                created_by_user_id = table.Column<int>(type: "integer", nullable: false),
                approved_by_user_id = table.Column<int>(type: "integer", nullable: true),
                approved_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_requisitions", x => x.id);
                table.ForeignKey(
                    name: "fk_requisitions_locations_issue_from_location_id",
                    column: x => x.issue_from_location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_requisitions_users_approved_by_user_id",
                    column: x => x.approved_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_requisitions_users_created_by_user_id",
                    column: x => x.created_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "requisition_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                requisition_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                item_id = table.Column<int>(type: "integer", nullable: false),
                unit_id = table.Column<int>(type: "integer", nullable: false),
                uom_factor = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                standard_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                approved_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                approved_standard_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                released_standard_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_requisition_lines", x => x.id);
                table.CheckConstraint("CK_RequisitionLines_Quantities", "quantity > 0 AND standard_quantity > 0 AND uom_factor > 0 AND released_standard_quantity >= 0 AND (approved_quantity IS NULL OR (approved_quantity >= 0 AND approved_quantity <= quantity))");
                table.ForeignKey(
                    name: "fk_requisition_lines_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_requisition_lines_requisitions_requisition_id",
                    column: x => x.requisition_id,
                    principalTable: "requisitions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_requisition_lines_units_of_measure_unit_id",
                    column: x => x.unit_id,
                    principalTable: "units_of_measure",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_requisition_lines_item_id",
            table: "requisition_lines",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_requisition_lines_requisition_id",
            table: "requisition_lines",
            column: "requisition_id");

        migrationBuilder.CreateIndex(
            name: "ix_requisition_lines_unit_id",
            table: "requisition_lines",
            column: "unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_requisitions_approved_by_user_id",
            table: "requisitions",
            column: "approved_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_requisitions_created_by_user_id",
            table: "requisitions",
            column: "created_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_requisitions_issue_from_location_id",
            table: "requisitions",
            column: "issue_from_location_id");

        migrationBuilder.CreateIndex(
            name: "ix_requisitions_job_order",
            table: "requisitions",
            column: "job_order");

        migrationBuilder.CreateIndex(
            name: "ix_requisitions_number",
            table: "requisitions",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_requisitions_status",
            table: "requisitions",
            column: "status");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "requisition_lines");

        migrationBuilder.DropTable(
            name: "requisitions");
    }
}
