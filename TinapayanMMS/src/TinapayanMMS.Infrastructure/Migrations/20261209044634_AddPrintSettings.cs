using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261209044634_AddPrintSettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "print_settings",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                paper_size = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                orientation = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                margins = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                shop_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                shop_address = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive"),
                logo = table.Column<byte[]>(type: "bytea", nullable: true),
                logo_content_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true, collation: "case_insensitive"),
                footer_note = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true, collation: "case_insensitive"),
                type_size = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_print_settings", x => x.id);
                table.CheckConstraint("CK_PrintSettings_LogoSize", "logo IS NULL OR octet_length(logo) <= 524288");
                table.CheckConstraint("CK_PrintSettings_LogoWhole", "(logo IS NULL AND logo_content_type IS NULL) OR (logo IS NOT NULL AND logo_content_type IS NOT NULL AND logo_content_type IN ('image/png', 'image/jpeg'))");
                table.CheckConstraint("CK_PrintSettings_Margins", "margins IN ('Normal', 'Narrow', 'Wide')");
                table.CheckConstraint("CK_PrintSettings_Orientation", "orientation IN ('Portrait', 'Landscape')");
                table.CheckConstraint("CK_PrintSettings_PaperSize", "paper_size IN ('A4', 'Letter', 'LongBond', 'Legal')");
                table.CheckConstraint("CK_PrintSettings_SingleRow", "id = 1");
                table.CheckConstraint("CK_PrintSettings_TypeSize", "type_size IN ('Normal', 'Compact', 'Large')");
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "print_settings");
    }
}
