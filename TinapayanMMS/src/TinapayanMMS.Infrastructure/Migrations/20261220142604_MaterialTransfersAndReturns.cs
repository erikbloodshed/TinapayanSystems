using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261220142604_MaterialTransfersAndReturns : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "material_transfers",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                transferred_on = table.Column<DateOnly>(type: "date", nullable: false),
                department_id = table.Column<int>(type: "integer", nullable: false),
                location_id = table.Column<int>(type: "integer", nullable: false),
                slip_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true, collation: "case_insensitive"),
                received_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                created_by_user_id = table.Column<int>(type: "integer", nullable: false),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_material_transfers", x => x.id);
                table.ForeignKey(
                    name: "fk_material_transfers_departments_department_id",
                    column: x => x.department_id,
                    principalTable: "departments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_material_transfers_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_material_transfers_users_created_by_user_id",
                    column: x => x.created_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stock_returns",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                direction = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                returned_on = table.Column<DateOnly>(type: "date", nullable: false),
                supplier_id = table.Column<int>(type: "integer", nullable: true),
                department_id = table.Column<int>(type: "integer", nullable: true),
                reference = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "case_insensitive"),
                remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                created_by_user_id = table.Column<int>(type: "integer", nullable: false),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_returns", x => x.id);
                table.CheckConstraint("CK_StockReturns_Party", "(direction = 'ToSupplier' AND supplier_id IS NOT NULL AND department_id IS NULL) OR (direction = 'ToStorage' AND department_id IS NOT NULL AND supplier_id IS NULL)");
                table.ForeignKey(
                    name: "fk_stock_returns_departments_department_id",
                    column: x => x.department_id,
                    principalTable: "departments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_returns_suppliers_supplier_id",
                    column: x => x.supplier_id,
                    principalTable: "suppliers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_returns_users_created_by_user_id",
                    column: x => x.created_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "issued_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                material_transfer_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                item_id = table.Column<int>(type: "integer", nullable: false),
                unit_id = table.Column<int>(type: "integer", nullable: false),
                uom_factor = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                standard_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                location_id = table.Column<int>(type: "integer", nullable: false),
                sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                brings_stock = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                issued_on = table.Column<DateOnly>(type: "date", nullable: false),
                removed = table.Column<bool>(type: "boolean", nullable: false),
                settled_item_id = table.Column<int>(type: "integer", nullable: true),
                settled_standard_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                settled_location_id = table.Column<int>(type: "integer", nullable: true),
                settled_sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                settled_brings_stock = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_issued_lines", x => x.id);
                table.CheckConstraint("CK_IssuedLines_NoStock", "brings_stock OR sublocation = ''");
                table.CheckConstraint("CK_IssuedLines_Quantity", "quantity > 0 AND standard_quantity > 0 AND uom_factor > 0 AND settled_standard_quantity >= 0");
                table.ForeignKey(
                    name: "fk_issued_lines_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_issued_lines_items_settled_item_id",
                    column: x => x.settled_item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_issued_lines_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_issued_lines_locations_settled_location_id",
                    column: x => x.settled_location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_issued_lines_material_transfers_material_transfer_id",
                    column: x => x.material_transfer_id,
                    principalTable: "material_transfers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_issued_lines_units_of_measure_unit_id",
                    column: x => x.unit_id,
                    principalTable: "units_of_measure",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stock_return_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                stock_return_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                received_line_id = table.Column<int>(type: "integer", nullable: true),
                issued_line_id = table.Column<int>(type: "integer", nullable: true),
                item_id = table.Column<int>(type: "integer", nullable: false),
                standard_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                location_id = table.Column<int>(type: "integer", nullable: false),
                sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                brings_stock = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                returned_on = table.Column<DateOnly>(type: "date", nullable: false),
                reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                removed = table.Column<bool>(type: "boolean", nullable: false),
                settled_item_id = table.Column<int>(type: "integer", nullable: true),
                settled_standard_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                settled_location_id = table.Column<int>(type: "integer", nullable: true),
                settled_sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                settled_brings_stock = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_return_lines", x => x.id);
                table.CheckConstraint("CK_StockReturnLines_NoStock", "brings_stock OR sublocation = ''");
                table.CheckConstraint("CK_StockReturnLines_Quantity", "standard_quantity > 0 AND settled_standard_quantity >= 0");
                table.CheckConstraint("CK_StockReturnLines_Source", "(received_line_id IS NULL) <> (issued_line_id IS NULL)");
                table.ForeignKey(
                    name: "fk_stock_return_lines_issued_lines_issued_line_id",
                    column: x => x.issued_line_id,
                    principalTable: "issued_lines",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_return_lines_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_return_lines_items_settled_item_id",
                    column: x => x.settled_item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_return_lines_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_return_lines_locations_settled_location_id",
                    column: x => x.settled_location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_return_lines_received_lines_received_line_id",
                    column: x => x.received_line_id,
                    principalTable: "received_lines",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_return_lines_stock_returns_stock_return_id",
                    column: x => x.stock_return_id,
                    principalTable: "stock_returns",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_issued_lines_item_id",
            table: "issued_lines",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_issued_lines_location_id",
            table: "issued_lines",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_issued_lines_material_transfer_id",
            table: "issued_lines",
            column: "material_transfer_id");

        migrationBuilder.CreateIndex(
            name: "ix_issued_lines_settled_item_id",
            table: "issued_lines",
            column: "settled_item_id");

        migrationBuilder.CreateIndex(
            name: "ix_issued_lines_settled_location_id",
            table: "issued_lines",
            column: "settled_location_id");

        migrationBuilder.CreateIndex(
            name: "ix_issued_lines_unit_id",
            table: "issued_lines",
            column: "unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_material_transfers_created_by_user_id",
            table: "material_transfers",
            column: "created_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_material_transfers_department_id",
            table: "material_transfers",
            column: "department_id");

        migrationBuilder.CreateIndex(
            name: "ix_material_transfers_location_id",
            table: "material_transfers",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_material_transfers_number",
            table: "material_transfers",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_material_transfers_status",
            table: "material_transfers",
            column: "status");

        migrationBuilder.CreateIndex(
            name: "ix_stock_return_lines_issued_line_id",
            table: "stock_return_lines",
            column: "issued_line_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_return_lines_item_id",
            table: "stock_return_lines",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_return_lines_location_id",
            table: "stock_return_lines",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_return_lines_received_line_id",
            table: "stock_return_lines",
            column: "received_line_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_return_lines_settled_item_id",
            table: "stock_return_lines",
            column: "settled_item_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_return_lines_settled_location_id",
            table: "stock_return_lines",
            column: "settled_location_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_return_lines_stock_return_id",
            table: "stock_return_lines",
            column: "stock_return_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_returns_created_by_user_id",
            table: "stock_returns",
            column: "created_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_returns_department_id",
            table: "stock_returns",
            column: "department_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_returns_number",
            table: "stock_returns",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_stock_returns_status",
            table: "stock_returns",
            column: "status");

        migrationBuilder.CreateIndex(
            name: "ix_stock_returns_supplier_id",
            table: "stock_returns",
            column: "supplier_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "stock_return_lines");

        migrationBuilder.DropTable(
            name: "issued_lines");

        migrationBuilder.DropTable(
            name: "stock_returns");

        migrationBuilder.DropTable(
            name: "material_transfers");
    }
}
