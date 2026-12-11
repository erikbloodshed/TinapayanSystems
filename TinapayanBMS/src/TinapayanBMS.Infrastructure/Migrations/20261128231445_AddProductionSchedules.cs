using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanBMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261128231445_AddProductionSchedules : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "approved_at",
            table: "saved_plans",
            type: "timestamp without time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "approved_by",
            table: "saved_plans",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<string>(
            name: "prepared_by",
            table: "saved_plans",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<int>(
            name: "revision",
            table: "saved_plans",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "schedule_number",
            table: "saved_plans",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<string>(
            name: "line_or_oven",
            table: "saved_plan_lines",
            type: "character varying(40)",
            maxLength: 40,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<string>(
            name: "shift",
            table: "saved_plan_lines",
            type: "character varying(40)",
            maxLength: 40,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.CreateTable(
            name: "form_series",
            columns: table => new
            {
                series = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false, collation: "case_insensitive"),
                year = table.Column<int>(type: "integer", nullable: false),
                next = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_form_series", x => new { x.series, x.year });
                table.CheckConstraint("ck_form_series_next", "next >= 1");
            });

        migrationBuilder.CreateTable(
            name: "saved_plan_orders",
            columns: table => new
            {
                saved_plan_id = table.Column<int>(type: "integer", nullable: false),
                production_order_id = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_saved_plan_orders", x => new { x.saved_plan_id, x.production_order_id });
                table.ForeignKey(
                    name: "fk_saved_plan_orders_production_orders_production_order_id",
                    column: x => x.production_order_id,
                    principalTable: "production_orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_saved_plan_orders_saved_plans_saved_plan_id",
                    column: x => x.saved_plan_id,
                    principalTable: "saved_plans",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_saved_plans_schedule_number",
            table: "saved_plans",
            column: "schedule_number",
            unique: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_saved_plans_approved",
            table: "saved_plans",
            sql: "(approved_by IS NULL) = (approved_at IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_saved_plans_revision",
            table: "saved_plans",
            sql: "revision >= 0");

        migrationBuilder.CreateIndex(
            name: "ix_saved_plan_orders_production_order_id",
            table: "saved_plan_orders",
            column: "production_order_id",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "form_series");

        migrationBuilder.DropTable(
            name: "saved_plan_orders");

        migrationBuilder.DropIndex(
            name: "ix_saved_plans_schedule_number",
            table: "saved_plans");

        migrationBuilder.DropCheckConstraint(
            name: "ck_saved_plans_approved",
            table: "saved_plans");

        migrationBuilder.DropCheckConstraint(
            name: "ck_saved_plans_revision",
            table: "saved_plans");

        migrationBuilder.DropColumn(
            name: "approved_at",
            table: "saved_plans");

        migrationBuilder.DropColumn(
            name: "approved_by",
            table: "saved_plans");

        migrationBuilder.DropColumn(
            name: "prepared_by",
            table: "saved_plans");

        migrationBuilder.DropColumn(
            name: "revision",
            table: "saved_plans");

        migrationBuilder.DropColumn(
            name: "schedule_number",
            table: "saved_plans");

        migrationBuilder.DropColumn(
            name: "line_or_oven",
            table: "saved_plan_lines");

        migrationBuilder.DropColumn(
            name: "shift",
            table: "saved_plan_lines");
    }
}
