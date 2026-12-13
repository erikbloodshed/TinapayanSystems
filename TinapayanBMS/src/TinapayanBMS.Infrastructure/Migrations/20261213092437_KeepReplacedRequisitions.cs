using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanBMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261213092437_KeepReplacedRequisitions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_material_requisitions_number",
            table: "material_requisitions");

        migrationBuilder.DropIndex(
            name: "ix_material_requisitions_saved_plan_id_schedule_revision",
            table: "material_requisitions");

        migrationBuilder.AddColumn<Guid>(
            name: "replaced_by",
            table: "material_requisitions",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "approved_grams",
            table: "material_requisition_line",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_material_requisitions_saved_plan_id_schedule_revision",
            table: "material_requisitions",
            columns: new[] { "saved_plan_id", "schedule_revision" },
            unique: true,
            filter: "replaced_by IS NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_material_requisitions_saved_plan_id_schedule_revision",
            table: "material_requisitions");

        migrationBuilder.DropColumn(
            name: "replaced_by",
            table: "material_requisitions");

        migrationBuilder.DropColumn(
            name: "approved_grams",
            table: "material_requisition_line");

        migrationBuilder.CreateIndex(
            name: "ix_material_requisitions_number",
            table: "material_requisitions",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_material_requisitions_saved_plan_id_schedule_revision",
            table: "material_requisitions",
            columns: new[] { "saved_plan_id", "schedule_revision" },
            unique: true,
            filter: "warehouse_status IS NULL OR warehouse_status NOT IN ('Rejected', 'Cancelled')");
    }
}
