using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261215061500_RemovePurchaseOrderApproval : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_purchase_orders_users_approved_by_user_id",
            table: "purchase_orders");

        migrationBuilder.DropIndex(
            name: "ix_purchase_orders_approved_by_user_id",
            table: "purchase_orders");

        migrationBuilder.DropColumn(
            name: "approved_at",
            table: "purchase_orders");

        migrationBuilder.DropColumn(
            name: "approved_by_user_id",
            table: "purchase_orders");

        migrationBuilder.DropColumn(
            name: "approved_unit_price",
            table: "purchase_order_lines");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "approved_at",
            table: "purchase_orders",
            type: "timestamp without time zone",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "approved_by_user_id",
            table: "purchase_orders",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "approved_unit_price",
            table: "purchase_order_lines",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_purchase_orders_approved_by_user_id",
            table: "purchase_orders",
            column: "approved_by_user_id");

        migrationBuilder.AddForeignKey(
            name: "fk_purchase_orders_users_approved_by_user_id",
            table: "purchase_orders",
            column: "approved_by_user_id",
            principalTable: "users",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }
}
