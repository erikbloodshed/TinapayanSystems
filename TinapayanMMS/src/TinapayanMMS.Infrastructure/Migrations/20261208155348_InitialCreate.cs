using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261208155348_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:CollationDefinition:case_insensitive", "und-u-ks-level2,und-u-ks-level2,icu,False")
            .Annotation("Npgsql:CollationSchemasResolved", true);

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
                table.CheckConstraint("CK_FormSeries_Next", "next >= 1");
            });

        migrationBuilder.CreateTable(
            name: "security_settings",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                session_hours = table.Column<int>(type: "integer", nullable: false),
                auto_lock_minutes = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_security_settings", x => x.id);
                table.CheckConstraint("CK_SecuritySettings_AutoLockMinutes", "auto_lock_minutes BETWEEN 0 AND 240");
                table.CheckConstraint("CK_SecuritySettings_SessionHours", "session_hours BETWEEN 1 AND 168");
            });

        migrationBuilder.CreateTable(
            name: "users",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                user_name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                full_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                password_hash = table.Column<byte[]>(type: "bytea", maxLength: 64, nullable: false),
                password_salt = table.Column<byte[]>(type: "bytea", maxLength: 64, nullable: false),
                password_iterations = table.Column<int>(type: "integer", nullable: false),
                password_changed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                is_administrator = table.Column<bool>(type: "boolean", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_users", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "user_access_rights",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                user_id = table.Column<int>(type: "integer", nullable: false),
                area = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                can_view = table.Column<bool>(type: "boolean", nullable: false),
                can_edit = table.Column<bool>(type: "boolean", nullable: false),
                can_approve = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_access_rights", x => x.id);
                table.ForeignKey(
                    name: "fk_user_access_rights_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "user_sessions",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                token_hash = table.Column<byte[]>(type: "bytea", maxLength: 32, nullable: false),
                user_id = table.Column<int>(type: "integer", nullable: false),
                pc_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                started_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                last_seen_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                ends_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                ended_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_sessions", x => x.id);
                table.ForeignKey(
                    name: "fk_user_sessions_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_user_access_rights_user_id_area",
            table: "user_access_rights",
            columns: new[] { "user_id", "area" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_user_sessions_token_hash",
            table: "user_sessions",
            column: "token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_user_sessions_user_id",
            table: "user_sessions",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_users_user_name",
            table: "users",
            column: "user_name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "form_series");

        migrationBuilder.DropTable(
            name: "security_settings");

        migrationBuilder.DropTable(
            name: "user_access_rights");

        migrationBuilder.DropTable(
            name: "user_sessions");

        migrationBuilder.DropTable(
            name: "users");

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:CollationDefinition:case_insensitive", "und-u-ks-level2,und-u-ks-level2,icu,False")
            .OldAnnotation("Npgsql:CollationSchemasResolved", true);
    }
}
