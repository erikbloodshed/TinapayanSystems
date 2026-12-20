using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261220151828_RetireRequisitionsAndReleases : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "stores_return_lines");

        migrationBuilder.DropTable(
            name: "release_lines");

        migrationBuilder.DropTable(
            name: "stores_returns");

        migrationBuilder.DropTable(
            name: "releases");

        migrationBuilder.DropTable(
            name: "requisition_lines");

        migrationBuilder.DropTable(
            name: "requisitions");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "requisitions",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                created_by_user_id = table.Column<int>(type: "integer", nullable: false),
                department_id = table.Column<int>(type: "integer", nullable: false),
                issue_from_location_id = table.Column<int>(type: "integer", nullable: false),
                needed_on = table.Column<DateOnly>(type: "date", nullable: false),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "case_insensitive"),
                reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                requested_on = table.Column<DateOnly>(type: "date", nullable: false),
                slip_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true, collation: "case_insensitive"),
                source_id = table.Column<Guid>(type: "uuid", nullable: true),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_requisitions", x => x.id);
                table.ForeignKey(
                    name: "fk_requisitions_departments_department_id",
                    column: x => x.department_id,
                    principalTable: "departments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_requisitions_locations_issue_from_location_id",
                    column: x => x.issue_from_location_id,
                    principalTable: "locations",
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
            name: "stores_returns",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                created_by_user_id = table.Column<int>(type: "integer", nullable: false),
                department_id = table.Column<int>(type: "integer", nullable: false),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "case_insensitive"),
                posted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                posted_by_user_id = table.Column<int>(type: "integer", nullable: true),
                remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                returned_on = table.Column<DateOnly>(type: "date", nullable: false),
                source_id = table.Column<Guid>(type: "uuid", nullable: true),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stores_returns", x => x.id);
                table.ForeignKey(
                    name: "fk_stores_returns_departments_department_id",
                    column: x => x.department_id,
                    principalTable: "departments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stores_returns_users_created_by_user_id",
                    column: x => x.created_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stores_returns_users_posted_by_user_id",
                    column: x => x.posted_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "releases",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                department_id = table.Column<int>(type: "integer", nullable: false),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                posted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                posted_by_user_id = table.Column<int>(type: "integer", nullable: false),
                received_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                released_on = table.Column<DateOnly>(type: "date", nullable: false),
                remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                requisition_id = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_releases", x => x.id);
                table.ForeignKey(
                    name: "fk_releases_departments_department_id",
                    column: x => x.department_id,
                    principalTable: "departments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_releases_requisitions_requisition_id",
                    column: x => x.requisition_id,
                    principalTable: "requisitions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_releases_users_posted_by_user_id",
                    column: x => x.posted_by_user_id,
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
                item_id = table.Column<int>(type: "integer", nullable: false),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                released_standard_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                requisition_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                standard_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                unit_id = table.Column<int>(type: "integer", nullable: false),
                uom_factor = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_requisition_lines", x => x.id);
                table.CheckConstraint("CK_RequisitionLines_Quantities", "quantity > 0 AND standard_quantity > 0 AND uom_factor > 0 AND released_standard_quantity >= 0");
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

        migrationBuilder.CreateTable(
            name: "release_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                brings_stock = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                item_id = table.Column<int>(type: "integer", nullable: false),
                location_id = table.Column<int>(type: "integer", nullable: false),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                release_id = table.Column<int>(type: "integer", nullable: false),
                requisition_line_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_release_lines", x => x.id);
                table.CheckConstraint("CK_ReleaseLines_NoStock", "brings_stock OR sublocation = ''");
                table.CheckConstraint("CK_ReleaseLines_Quantity", "quantity > 0");
                table.ForeignKey(
                    name: "fk_release_lines_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_release_lines_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_release_lines_releases_release_id",
                    column: x => x.release_id,
                    principalTable: "releases",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_release_lines_requisition_line_requisition_line_id",
                    column: x => x.requisition_line_id,
                    principalTable: "requisition_lines",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stores_return_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                item_id = table.Column<int>(type: "integer", nullable: false),
                location_id = table.Column<int>(type: "integer", nullable: false),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                release_line_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                stores_return_id = table.Column<int>(type: "integer", nullable: false),
                sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stores_return_lines", x => x.id);
                table.CheckConstraint("CK_StoresReturnLines_Quantity", "quantity > 0");
                table.ForeignKey(
                    name: "fk_stores_return_lines_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stores_return_lines_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stores_return_lines_release_lines_release_line_id",
                    column: x => x.release_line_id,
                    principalTable: "release_lines",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stores_return_lines_stores_returns_stores_return_id",
                    column: x => x.stores_return_id,
                    principalTable: "stores_returns",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_release_lines_item_id",
            table: "release_lines",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_release_lines_location_id",
            table: "release_lines",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_release_lines_release_id",
            table: "release_lines",
            column: "release_id");

        migrationBuilder.CreateIndex(
            name: "ix_release_lines_requisition_line_id",
            table: "release_lines",
            column: "requisition_line_id");

        migrationBuilder.CreateIndex(
            name: "ix_releases_department_id",
            table: "releases",
            column: "department_id");

        migrationBuilder.CreateIndex(
            name: "ix_releases_number",
            table: "releases",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_releases_posted_by_user_id",
            table: "releases",
            column: "posted_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_releases_requisition_id",
            table: "releases",
            column: "requisition_id");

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
            name: "ix_requisitions_created_by_user_id",
            table: "requisitions",
            column: "created_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_requisitions_department_id",
            table: "requisitions",
            column: "department_id");

        migrationBuilder.CreateIndex(
            name: "ix_requisitions_issue_from_location_id",
            table: "requisitions",
            column: "issue_from_location_id");

        migrationBuilder.CreateIndex(
            name: "ix_requisitions_number",
            table: "requisitions",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_requisitions_source_id",
            table: "requisitions",
            column: "source_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_requisitions_status",
            table: "requisitions",
            column: "status");

        migrationBuilder.CreateIndex(
            name: "ix_stores_return_lines_item_id",
            table: "stores_return_lines",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_stores_return_lines_location_id",
            table: "stores_return_lines",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_stores_return_lines_release_line_id",
            table: "stores_return_lines",
            column: "release_line_id");

        migrationBuilder.CreateIndex(
            name: "ix_stores_return_lines_stores_return_id",
            table: "stores_return_lines",
            column: "stores_return_id");

        migrationBuilder.CreateIndex(
            name: "ix_stores_returns_created_by_user_id",
            table: "stores_returns",
            column: "created_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_stores_returns_department_id",
            table: "stores_returns",
            column: "department_id");

        migrationBuilder.CreateIndex(
            name: "ix_stores_returns_number",
            table: "stores_returns",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_stores_returns_posted_by_user_id",
            table: "stores_returns",
            column: "posted_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_stores_returns_source_id",
            table: "stores_returns",
            column: "source_id",
            unique: true);
    }
}
