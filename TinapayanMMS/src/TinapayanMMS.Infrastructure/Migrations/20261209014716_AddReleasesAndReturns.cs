using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261209014716_AddReleasesAndReturns : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "releases",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                requisition_id = table.Column<int>(type: "integer", nullable: false),
                released_on = table.Column<DateOnly>(type: "date", nullable: false),
                job_order = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                received_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                posted_by_user_id = table.Column<int>(type: "integer", nullable: false),
                posted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_releases", x => x.id);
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
            name: "stores_returns",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "case_insensitive"),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                returned_on = table.Column<DateOnly>(type: "date", nullable: false),
                job_order = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                created_by_user_id = table.Column<int>(type: "integer", nullable: false),
                posted_by_user_id = table.Column<int>(type: "integer", nullable: true),
                posted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stores_returns", x => x.id);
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
            name: "release_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                release_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                requisition_line_id = table.Column<int>(type: "integer", nullable: false),
                item_id = table.Column<int>(type: "integer", nullable: false),
                lot_id = table.Column<int>(type: "integer", nullable: false),
                location_id = table.Column<int>(type: "integer", nullable: false),
                sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_release_lines", x => x.id);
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
                table.ForeignKey(
                    name: "fk_release_lines_stock_lots_lot_id",
                    column: x => x.lot_id,
                    principalTable: "stock_lots",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stores_return_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                stores_return_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                release_line_id = table.Column<int>(type: "integer", nullable: false),
                item_id = table.Column<int>(type: "integer", nullable: false),
                lot_id = table.Column<int>(type: "integer", nullable: false),
                location_id = table.Column<int>(type: "integer", nullable: false),
                sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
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
                    name: "fk_stores_return_lines_stock_lots_lot_id",
                    column: x => x.lot_id,
                    principalTable: "stock_lots",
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
            name: "ix_release_lines_lot_id",
            table: "release_lines",
            column: "lot_id");

        migrationBuilder.CreateIndex(
            name: "ix_release_lines_release_id",
            table: "release_lines",
            column: "release_id");

        migrationBuilder.CreateIndex(
            name: "ix_release_lines_requisition_line_id",
            table: "release_lines",
            column: "requisition_line_id");

        migrationBuilder.CreateIndex(
            name: "ix_releases_job_order",
            table: "releases",
            column: "job_order");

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
            name: "ix_stores_return_lines_item_id",
            table: "stores_return_lines",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_stores_return_lines_location_id",
            table: "stores_return_lines",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_stores_return_lines_lot_id",
            table: "stores_return_lines",
            column: "lot_id");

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
            name: "ix_stores_returns_job_order",
            table: "stores_returns",
            column: "job_order");

        migrationBuilder.CreateIndex(
            name: "ix_stores_returns_number",
            table: "stores_returns",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_stores_returns_posted_by_user_id",
            table: "stores_returns",
            column: "posted_by_user_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "stores_return_lines");

        migrationBuilder.DropTable(
            name: "release_lines");

        migrationBuilder.DropTable(
            name: "stores_returns");

        migrationBuilder.DropTable(
            name: "releases");
    }
}
