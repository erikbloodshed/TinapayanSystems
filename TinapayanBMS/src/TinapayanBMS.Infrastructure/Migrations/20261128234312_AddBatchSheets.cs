using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanBMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261128234312_AddBatchSheets : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "batch_sheet_id",
            table: "packs",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "batch_sheets",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                saved_plan_id = table.Column<int>(type: "integer", nullable: false),
                schedule_revision = table.Column<int>(type: "integer", nullable: false),
                rms_sub_assembly_id = table.Column<int>(type: "integer", nullable: false),
                mix_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                batch_number = table.Column<int>(type: "integer", nullable: false),
                batch_count = table.Column<int>(type: "integer", nullable: false),
                for_text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, collation: "case_insensitive"),
                orders_served = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, collation: "case_insensitive"),
                make_on = table.Column<DateOnly>(type: "date", nullable: true),
                issued_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                voided_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_batch_sheets", x => x.id);
                table.CheckConstraint("ck_batch_sheets_batch", "batch_number >= 1 AND batch_number <= batch_count");
                table.ForeignKey(
                    name: "fk_batch_sheets_saved_plans_saved_plan_id",
                    column: x => x.saved_plan_id,
                    principalTable: "saved_plans",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_packs_batch_sheet_id",
            table: "packs",
            column: "batch_sheet_id");

        migrationBuilder.CreateIndex(
            name: "ix_batch_sheets_number",
            table: "batch_sheets",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_batch_sheets_saved_plan_id",
            table: "batch_sheets",
            column: "saved_plan_id");

        migrationBuilder.AddForeignKey(
            name: "fk_packs_batch_sheets_batch_sheet_id",
            table: "packs",
            column: "batch_sheet_id",
            principalTable: "batch_sheets",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_packs_batch_sheets_batch_sheet_id",
            table: "packs");

        migrationBuilder.DropTable(
            name: "batch_sheets");

        migrationBuilder.DropIndex(
            name: "ix_packs_batch_sheet_id",
            table: "packs");

        migrationBuilder.DropColumn(
            name: "batch_sheet_id",
            table: "packs");
    }
}
