using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261225044434_SaveKeys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "save_keys",
            columns: table => new
            {
                key = table.Column<Guid>(type: "uuid", nullable: false),
                contents = table.Column<byte[]>(type: "bytea", nullable: false),
                result = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false, collation: "case_insensitive"),
                saved_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_save_keys", x => x.key);
            });

        migrationBuilder.CreateIndex(
            name: "ix_save_keys_saved_at",
            table: "save_keys",
            column: "saved_at");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "save_keys");
    }
}
