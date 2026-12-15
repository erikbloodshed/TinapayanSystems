using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261215064215_RequisitionsReleasedInOneGo : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_requisitions_users_approved_by_user_id",
            table: "requisitions");

        migrationBuilder.DropIndex(
            name: "ix_requisitions_approved_by_user_id",
            table: "requisitions");

        migrationBuilder.DropCheckConstraint(
            name: "CK_RequisitionLines_Quantities",
            table: "requisition_lines");

        migrationBuilder.DropColumn(
            name: "approved_at",
            table: "requisitions");

        migrationBuilder.DropColumn(
            name: "approved_by_user_id",
            table: "requisitions");

        migrationBuilder.DropColumn(
            name: "approved_quantity",
            table: "requisition_lines");

        migrationBuilder.DropColumn(
            name: "approved_standard_quantity",
            table: "requisition_lines");

        migrationBuilder.AddColumn<string>(
            name: "slip_number",
            table: "requisitions",
            type: "character varying(30)",
            maxLength: 30,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddCheckConstraint(
            name: "CK_RequisitionLines_Quantities",
            table: "requisition_lines",
            sql: "quantity > 0 AND standard_quantity > 0 AND uom_factor > 0 AND released_standard_quantity >= 0");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_RequisitionLines_Quantities",
            table: "requisition_lines");

        migrationBuilder.DropColumn(
            name: "slip_number",
            table: "requisitions");

        migrationBuilder.AddColumn<DateTime>(
            name: "approved_at",
            table: "requisitions",
            type: "timestamp without time zone",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "approved_by_user_id",
            table: "requisitions",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "approved_quantity",
            table: "requisition_lines",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "approved_standard_quantity",
            table: "requisition_lines",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_requisitions_approved_by_user_id",
            table: "requisitions",
            column: "approved_by_user_id");

        migrationBuilder.AddCheckConstraint(
            name: "CK_RequisitionLines_Quantities",
            table: "requisition_lines",
            sql: "quantity > 0 AND standard_quantity > 0 AND uom_factor > 0 AND released_standard_quantity >= 0 AND (approved_quantity IS NULL OR (approved_quantity >= 0 AND approved_quantity <= quantity))");

        migrationBuilder.AddForeignKey(
            name: "fk_requisitions_users_approved_by_user_id",
            table: "requisitions",
            column: "approved_by_user_id",
            principalTable: "users",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }
}
