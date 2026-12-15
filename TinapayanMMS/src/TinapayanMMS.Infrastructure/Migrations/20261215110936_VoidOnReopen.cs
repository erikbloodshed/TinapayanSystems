using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261215110936_VoidOnReopen : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "voided_at",
            table: "supplier_returns",
            type: "timestamp without time zone",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "voided_by_user_id",
            table: "supplier_returns",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "voided_at",
            table: "receipts",
            type: "timestamp without time zone",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "voided_by_user_id",
            table: "receipts",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_supplier_returns_voided_by_user_id",
            table: "supplier_returns",
            column: "voided_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_receipts_voided_by_user_id",
            table: "receipts",
            column: "voided_by_user_id");

        migrationBuilder.AddForeignKey(
            name: "fk_receipts_users_voided_by_user_id",
            table: "receipts",
            column: "voided_by_user_id",
            principalTable: "users",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_supplier_returns_users_voided_by_user_id",
            table: "supplier_returns",
            column: "voided_by_user_id",
            principalTable: "users",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_receipts_users_voided_by_user_id",
            table: "receipts");

        migrationBuilder.DropForeignKey(
            name: "fk_supplier_returns_users_voided_by_user_id",
            table: "supplier_returns");

        migrationBuilder.DropIndex(
            name: "ix_supplier_returns_voided_by_user_id",
            table: "supplier_returns");

        migrationBuilder.DropIndex(
            name: "ix_receipts_voided_by_user_id",
            table: "receipts");

        migrationBuilder.DropColumn(
            name: "voided_at",
            table: "supplier_returns");

        migrationBuilder.DropColumn(
            name: "voided_by_user_id",
            table: "supplier_returns");

        migrationBuilder.DropColumn(
            name: "voided_at",
            table: "receipts");

        migrationBuilder.DropColumn(
            name: "voided_by_user_id",
            table: "receipts");
    }
}
