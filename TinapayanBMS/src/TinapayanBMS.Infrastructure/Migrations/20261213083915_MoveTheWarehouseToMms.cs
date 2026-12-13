using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanBMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261213083915_MoveTheWarehouseToMms : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_material_requisition_release_stock_locations_location_id",
            table: "material_requisition_release");

        migrationBuilder.DropForeignKey(
            name: "fk_stock_movements_stock_receipts_receipt_id",
            table: "stock_movements");

        migrationBuilder.DropTable(
            name: "purchase_lines");

        migrationBuilder.DropTable(
            name: "stock_receipt_lines");

        migrationBuilder.DropTable(
            name: "stock_receipts");

        migrationBuilder.DropTable(
            name: "purchases");

        migrationBuilder.DropIndex(
            name: "ix_stock_movements_receipt_id",
            table: "stock_movements");

        migrationBuilder.DropIndex(
            name: "ix_material_requisitions_saved_plan_id_schedule_revision",
            table: "material_requisitions");

        migrationBuilder.DropIndex(
            name: "ix_material_requisition_release_location_id",
            table: "material_requisition_release");

        migrationBuilder.DropCheckConstraint(
            name: "ck_material_requirement_lines_counts",
            table: "material_requirement_lines");

        migrationBuilder.DeleteData(
            table: "stock_locations",
            keyColumn: "id",
            keyValue: 2);

        migrationBuilder.DropColumn(
            name: "receipt_id",
            table: "stock_movements");

        migrationBuilder.DropColumn(
            name: "is_active",
            table: "stock_locations");

        migrationBuilder.DropColumn(
            name: "store",
            table: "stock_locations");

        migrationBuilder.DropColumn(
            name: "xmin",
            table: "stock_locations");

        migrationBuilder.DropColumn(
            name: "counted_in_at",
            table: "material_requisitions");

        migrationBuilder.DropColumn(
            name: "counted_in_by",
            table: "material_requisitions");

        migrationBuilder.DropColumn(
            name: "location_id",
            table: "material_requisition_release");

        migrationBuilder.DropColumn(
            name: "primary_counted_by",
            table: "material_requirements");

        migrationBuilder.DropColumn(
            name: "primary_card",
            table: "material_requirement_lines");

        migrationBuilder.DropColumn(
            name: "purchase_needed_by",
            table: "material_requirement_lines");

        migrationBuilder.DropColumn(
            name: "purchase_number",
            table: "material_requirement_lines");

        migrationBuilder.RenameColumn(
            name: "released_by",
            table: "material_requisitions",
            newName: "decided_by");

        migrationBuilder.RenameColumn(
            name: "released_at",
            table: "material_requisitions",
            newName: "warehouse_read_at");

        migrationBuilder.RenameColumn(
            name: "sort_order",
            table: "material_requisition_release",
            newName: "mms_release_line_id");

        migrationBuilder.RenameColumn(
            name: "primary_counted_at",
            table: "material_requirements",
            newName: "warehouse_read_at");

        migrationBuilder.RenameColumn(
            name: "primary_counted",
            table: "material_requirement_lines",
            newName: "warehouse_grams");

        migrationBuilder.AlterColumn<string>(
            name: "lot",
            table: "stock_movements",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            collation: "case_insensitive",
            oldClrType: typeof(string),
            oldType: "character varying(40)",
            oldMaxLength: 40,
            oldCollation: "case_insensitive");

        migrationBuilder.AlterColumn<string>(
            name: "lot",
            table: "stock_adjustments",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            collation: "case_insensitive",
            oldClrType: typeof(string),
            oldType: "character varying(40)",
            oldMaxLength: 40,
            oldCollation: "case_insensitive");

        migrationBuilder.AlterColumn<string>(
            name: "number",
            table: "material_requisitions",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true,
            collation: "case_insensitive",
            oldClrType: typeof(string),
            oldType: "character varying(20)",
            oldMaxLength: 20,
            oldCollation: "case_insensitive");

        migrationBuilder.AddColumn<Guid>(
            name: "source_id",
            table: "material_requisitions",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.AddColumn<string>(
            name: "warehouse_reason",
            table: "material_requisitions",
            type: "character varying(300)",
            maxLength: 300,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<string>(
            name: "warehouse_status",
            table: "material_requisitions",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AlterColumn<string>(
            name: "lot",
            table: "material_requisition_release",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            collation: "case_insensitive",
            oldClrType: typeof(string),
            oldType: "character varying(40)",
            oldMaxLength: 40,
            oldCollation: "case_insensitive");

        migrationBuilder.AddColumn<DateTime>(
            name: "counted_in_at",
            table: "material_requisition_release",
            type: "timestamp without time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "counted_in_by",
            table: "material_requisition_release",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<string>(
            name: "release_number",
            table: "material_requisition_release",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "",
            collation: "case_insensitive");

        migrationBuilder.AddColumn<DateOnly>(
            name: "released_on",
            table: "material_requisition_release",
            type: "date",
            nullable: false,
            defaultValue: new DateOnly(1, 1, 1));

        migrationBuilder.AddColumn<Guid>(
            name: "return_id",
            table: "material_requisition_release",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "return_sent_at",
            table: "material_requisition_release",
            type: "timestamp without time zone",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_material_requisitions_saved_plan_id_schedule_revision",
            table: "material_requisitions",
            columns: new[] { "saved_plan_id", "schedule_revision" },
            unique: true,
            filter: "warehouse_status IS NULL OR warehouse_status NOT IN ('Rejected', 'Cancelled')");

        migrationBuilder.CreateIndex(
            name: "ix_material_requisitions_source_id",
            table: "material_requisitions",
            column: "source_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_material_requisition_release_mms_release_line_id",
            table: "material_requisition_release",
            column: "mms_release_line_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_material_requisition_release_return_id",
            table: "material_requisition_release",
            column: "return_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_material_requirement_lines_counts",
            table: "material_requirement_lines",
            sql: "(pre_weigh_counted IS NULL OR pre_weigh_counted >= 0) AND (warehouse_grams IS NULL OR warehouse_grams >= 0)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_material_requisitions_saved_plan_id_schedule_revision",
            table: "material_requisitions");

        migrationBuilder.DropIndex(
            name: "ix_material_requisitions_source_id",
            table: "material_requisitions");

        migrationBuilder.DropIndex(
            name: "ix_material_requisition_release_mms_release_line_id",
            table: "material_requisition_release");

        migrationBuilder.DropIndex(
            name: "ix_material_requisition_release_return_id",
            table: "material_requisition_release");

        migrationBuilder.DropCheckConstraint(
            name: "ck_material_requirement_lines_counts",
            table: "material_requirement_lines");

        migrationBuilder.DropColumn(
            name: "source_id",
            table: "material_requisitions");

        migrationBuilder.DropColumn(
            name: "warehouse_reason",
            table: "material_requisitions");

        migrationBuilder.DropColumn(
            name: "warehouse_status",
            table: "material_requisitions");

        migrationBuilder.DropColumn(
            name: "counted_in_at",
            table: "material_requisition_release");

        migrationBuilder.DropColumn(
            name: "counted_in_by",
            table: "material_requisition_release");

        migrationBuilder.DropColumn(
            name: "release_number",
            table: "material_requisition_release");

        migrationBuilder.DropColumn(
            name: "released_on",
            table: "material_requisition_release");

        migrationBuilder.DropColumn(
            name: "return_id",
            table: "material_requisition_release");

        migrationBuilder.DropColumn(
            name: "return_sent_at",
            table: "material_requisition_release");

        migrationBuilder.RenameColumn(
            name: "warehouse_read_at",
            table: "material_requisitions",
            newName: "released_at");

        migrationBuilder.RenameColumn(
            name: "decided_by",
            table: "material_requisitions",
            newName: "released_by");

        migrationBuilder.RenameColumn(
            name: "mms_release_line_id",
            table: "material_requisition_release",
            newName: "sort_order");

        migrationBuilder.RenameColumn(
            name: "warehouse_read_at",
            table: "material_requirements",
            newName: "primary_counted_at");

        migrationBuilder.RenameColumn(
            name: "warehouse_grams",
            table: "material_requirement_lines",
            newName: "primary_counted");

        migrationBuilder.AlterColumn<string>(
            name: "lot",
            table: "stock_movements",
            type: "character varying(40)",
            maxLength: 40,
            nullable: false,
            collation: "case_insensitive",
            oldClrType: typeof(string),
            oldType: "character varying(50)",
            oldMaxLength: 50,
            oldCollation: "case_insensitive");

        migrationBuilder.AddColumn<int>(
            name: "receipt_id",
            table: "stock_movements",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_active",
            table: "stock_locations",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "store",
            table: "stock_locations",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<uint>(
            name: "xmin",
            table: "stock_locations",
            type: "xid",
            rowVersion: true,
            nullable: false,
            defaultValue: 0u);

        migrationBuilder.AlterColumn<string>(
            name: "lot",
            table: "stock_adjustments",
            type: "character varying(40)",
            maxLength: 40,
            nullable: false,
            collation: "case_insensitive",
            oldClrType: typeof(string),
            oldType: "character varying(50)",
            oldMaxLength: 50,
            oldCollation: "case_insensitive");

        migrationBuilder.AlterColumn<string>(
            name: "number",
            table: "material_requisitions",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "",
            collation: "case_insensitive",
            oldClrType: typeof(string),
            oldType: "character varying(20)",
            oldMaxLength: 20,
            oldNullable: true,
            oldCollation: "case_insensitive");

        migrationBuilder.AddColumn<DateTime>(
            name: "counted_in_at",
            table: "material_requisitions",
            type: "timestamp without time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "counted_in_by",
            table: "material_requisitions",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AlterColumn<string>(
            name: "lot",
            table: "material_requisition_release",
            type: "character varying(40)",
            maxLength: 40,
            nullable: false,
            collation: "case_insensitive",
            oldClrType: typeof(string),
            oldType: "character varying(50)",
            oldMaxLength: 50,
            oldCollation: "case_insensitive");

        migrationBuilder.AddColumn<int>(
            name: "location_id",
            table: "material_requisition_release",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "primary_counted_by",
            table: "material_requirements",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<decimal>(
            name: "primary_card",
            table: "material_requirement_lines",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "purchase_needed_by",
            table: "material_requirement_lines",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "purchase_number",
            table: "material_requirement_lines",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.CreateTable(
            name: "purchases",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                approved = table.Column<bool>(type: "boolean", nullable: true),
                confirmed_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                decided_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                decided_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                decline_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive"),
                estimated_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                material_requirement_id = table.Column<int>(type: "integer", nullable: true),
                needed_by = table.Column<DateOnly>(type: "date", nullable: false),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                ordered_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                ordered_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                raised_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                raised_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                supplier = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_purchases", x => x.id);
                table.CheckConstraint("ck_purchases_costs", "estimated_cost >= 0 AND (confirmed_cost IS NULL OR confirmed_cost >= 0)");
                table.ForeignKey(
                    name: "fk_purchases_material_requirements_material_requirement_id",
                    column: x => x.material_requirement_id,
                    principalTable: "material_requirements",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "purchase_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                buy_text = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false, collation: "case_insensitive"),
                estimated_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                grams = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                material_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                purchase_id = table.Column<int>(type: "integer", nullable: false),
                rms_material_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_purchase_lines", x => x.id);
                table.CheckConstraint("ck_purchase_lines_grams", "grams > 0");
                table.ForeignKey(
                    name: "fk_purchase_lines_purchases_purchase_id",
                    column: x => x.purchase_id,
                    principalTable: "purchases",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "stock_receipts",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                delivery_reference = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true, collation: "case_insensitive"),
                location_id = table.Column<int>(type: "integer", nullable: false),
                notes = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive"),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                purchase_id = table.Column<int>(type: "integer", nullable: true),
                received_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                received_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                supplier = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_receipts", x => x.id);
                table.ForeignKey(
                    name: "fk_stock_receipts_purchases_purchase_id",
                    column: x => x.purchase_id,
                    principalTable: "purchases",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stock_receipts_stock_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "stock_locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stock_receipt_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                expiry = table.Column<DateOnly>(type: "date", nullable: false),
                is_accepted = table.Column<bool>(type: "boolean", nullable: false),
                lot = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false, collation: "case_insensitive"),
                material_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                reject_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive"),
                rms_material_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                stock_receipt_id = table.Column<int>(type: "integer", nullable: false),
                temperature_c = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stock_receipt_lines", x => x.id);
                table.CheckConstraint("ck_stock_receipt_lines_quantity", "quantity > 0");
                table.ForeignKey(
                    name: "fk_stock_receipt_lines_stock_receipts_stock_receipt_id",
                    column: x => x.stock_receipt_id,
                    principalTable: "stock_receipts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.UpdateData(
            table: "stock_locations",
            keyColumn: "id",
            keyValue: 1,
            columns: new[] { "is_active", "store" },
            values: new object[] { true, "PreWeigh" });

        migrationBuilder.InsertData(
            table: "stock_locations",
            columns: new[] { "id", "is_active", "name", "store" },
            values: new object[] { 2, true, "Warehouse", "Primary" });

        migrationBuilder.CreateIndex(
            name: "ix_stock_movements_receipt_id",
            table: "stock_movements",
            column: "receipt_id");

        migrationBuilder.CreateIndex(
            name: "ix_material_requisitions_saved_plan_id_schedule_revision",
            table: "material_requisitions",
            columns: new[] { "saved_plan_id", "schedule_revision" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_material_requisition_release_location_id",
            table: "material_requisition_release",
            column: "location_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_material_requirement_lines_counts",
            table: "material_requirement_lines",
            sql: "(pre_weigh_counted IS NULL OR pre_weigh_counted >= 0) AND (primary_counted IS NULL OR primary_counted >= 0)");

        migrationBuilder.CreateIndex(
            name: "ix_purchase_lines_purchase_id",
            table: "purchase_lines",
            column: "purchase_id");

        migrationBuilder.CreateIndex(
            name: "ix_purchases_material_requirement_id",
            table: "purchases",
            column: "material_requirement_id");

        migrationBuilder.CreateIndex(
            name: "ix_purchases_number",
            table: "purchases",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_stock_receipt_lines_stock_receipt_id",
            table: "stock_receipt_lines",
            column: "stock_receipt_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_receipts_location_id",
            table: "stock_receipts",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_receipts_number",
            table: "stock_receipts",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_stock_receipts_purchase_id",
            table: "stock_receipts",
            column: "purchase_id");

        migrationBuilder.AddForeignKey(
            name: "fk_material_requisition_release_stock_locations_location_id",
            table: "material_requisition_release",
            column: "location_id",
            principalTable: "stock_locations",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_stock_movements_stock_receipts_receipt_id",
            table: "stock_movements",
            column: "receipt_id",
            principalTable: "stock_receipts",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }
}
