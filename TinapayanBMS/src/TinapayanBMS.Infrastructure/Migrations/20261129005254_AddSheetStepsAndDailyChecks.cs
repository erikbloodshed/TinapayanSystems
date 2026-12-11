using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanBMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261129005254_AddSheetStepsAndDailyChecks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "weighed_by",
            table: "packs",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<decimal>(
            name: "actual_grams",
            table: "pack_lines",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "expiry",
            table: "pack_lines",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "lot",
            table: "pack_lines",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<string>(
            name: "check_note",
            table: "batch_sheets",
            type: "character varying(500)",
            maxLength: 500,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<bool>(
            name: "check_passed",
            table: "batch_sheets",
            type: "boolean",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "checked_at",
            table: "batch_sheets",
            type: "timestamp without time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "checked_by",
            table: "batch_sheets",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<DateTime>(
            name: "received_at",
            table: "batch_sheets",
            type: "timestamp without time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "received_by",
            table: "batch_sheets",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<DateTime>(
            name: "released_at",
            table: "batch_sheets",
            type: "timestamp without time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "released_by",
            table: "batch_sheets",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<uint>(
            name: "xmin",
            table: "batch_sheets",
            type: "xid",
            rowVersion: true,
            nullable: false,
            defaultValue: 0u);

        migrationBuilder.CreateTable(
            name: "daily_check_reviews",
            columns: table => new
            {
                day = table.Column<DateOnly>(type: "date", nullable: false),
                reviewed_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                reviewed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_daily_check_reviews", x => x.day);
            });

        migrationBuilder.CreateTable(
            name: "daily_checks",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                at = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                equipment = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                expected = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                reading = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                is_within = table.Column<bool>(type: "boolean", nullable: false),
                action_taken = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive"),
                checked_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_daily_checks", x => x.id);
            });

        migrationBuilder.AddCheckConstraint(
            name: "ck_pack_lines_actual_grams",
            table: "pack_lines",
            sql: "actual_grams IS NULL OR actual_grams >= 0");

        migrationBuilder.CreateIndex(
            name: "ix_daily_checks_day",
            table: "daily_checks",
            column: "day");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "daily_check_reviews");

        migrationBuilder.DropTable(
            name: "daily_checks");

        migrationBuilder.DropCheckConstraint(
            name: "ck_pack_lines_actual_grams",
            table: "pack_lines");

        migrationBuilder.DropColumn(
            name: "weighed_by",
            table: "packs");

        migrationBuilder.DropColumn(
            name: "actual_grams",
            table: "pack_lines");

        migrationBuilder.DropColumn(
            name: "expiry",
            table: "pack_lines");

        migrationBuilder.DropColumn(
            name: "lot",
            table: "pack_lines");

        migrationBuilder.DropColumn(
            name: "check_note",
            table: "batch_sheets");

        migrationBuilder.DropColumn(
            name: "check_passed",
            table: "batch_sheets");

        migrationBuilder.DropColumn(
            name: "checked_at",
            table: "batch_sheets");

        migrationBuilder.DropColumn(
            name: "checked_by",
            table: "batch_sheets");

        migrationBuilder.DropColumn(
            name: "received_at",
            table: "batch_sheets");

        migrationBuilder.DropColumn(
            name: "received_by",
            table: "batch_sheets");

        migrationBuilder.DropColumn(
            name: "released_at",
            table: "batch_sheets");

        migrationBuilder.DropColumn(
            name: "released_by",
            table: "batch_sheets");

        migrationBuilder.DropColumn(
            name: "xmin",
            table: "batch_sheets");
    }
}
