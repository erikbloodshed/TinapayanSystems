using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261213082409_AddAppKeysAndSourceIds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "source_id",
            table: "stores_returns",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "source_id",
            table: "requisitions",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "app_keys",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false, collation: "case_insensitive"),
                key_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                user_id = table.Column<int>(type: "integer", nullable: false),
                department_id = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                last_used_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_app_keys", x => x.id);
                table.ForeignKey(
                    name: "fk_app_keys_departments_department_id",
                    column: x => x.department_id,
                    principalTable: "departments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_app_keys_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_stores_returns_source_id",
            table: "stores_returns",
            column: "source_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_requisitions_source_id",
            table: "requisitions",
            column: "source_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_app_keys_department_id",
            table: "app_keys",
            column: "department_id");

        migrationBuilder.CreateIndex(
            name: "ix_app_keys_key_hash",
            table: "app_keys",
            column: "key_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_app_keys_user_id",
            table: "app_keys",
            column: "user_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "app_keys");

        migrationBuilder.DropIndex(
            name: "ix_stores_returns_source_id",
            table: "stores_returns");

        migrationBuilder.DropIndex(
            name: "ix_requisitions_source_id",
            table: "requisitions");

        migrationBuilder.DropColumn(
            name: "source_id",
            table: "stores_returns");

        migrationBuilder.DropColumn(
            name: "source_id",
            table: "requisitions");
    }
}
