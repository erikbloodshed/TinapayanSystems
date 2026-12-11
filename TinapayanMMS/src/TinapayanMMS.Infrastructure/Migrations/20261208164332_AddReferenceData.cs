using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261208164332_AddReferenceData : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "item_categories",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false, collation: "case_insensitive"),
                code_format = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_item_categories", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "locations",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false, collation: "case_insensitive"),
                is_active = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_locations", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "stores_settings",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                near_expiry_days = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stores_settings", x => x.id);
                table.CheckConstraint("CK_StoresSettings_NearExpiryDays", "near_expiry_days BETWEEN 0 AND 365");
            });

        migrationBuilder.CreateTable(
            name: "suppliers",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                contact_person = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "case_insensitive"),
                email = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                tin = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true, collation: "case_insensitive"),
                terms = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                lead_time_days = table.Column<int>(type: "integer", nullable: true),
                remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_suppliers", x => x.id);
                table.CheckConstraint("CK_Suppliers_LeadTimeDays", "lead_time_days IS NULL OR lead_time_days BETWEEN 0 AND 365");
            });

        migrationBuilder.CreateTable(
            name: "units_of_measure",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                abbreviation = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_units_of_measure", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "sublocations",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                location_id = table.Column<int>(type: "integer", nullable: false),
                name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sublocations", x => x.id);
                table.ForeignKey(
                    name: "fk_sublocations_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            table: "locations",
            columns: new[] { "id", "is_active", "name" },
            values: new object[] { 1, true, "Warehouse" });

        migrationBuilder.CreateIndex(
            name: "ix_item_categories_name",
            table: "item_categories",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_locations_name",
            table: "locations",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_sublocations_location_id_name",
            table: "sublocations",
            columns: new[] { "location_id", "name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_suppliers_name",
            table: "suppliers",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_units_of_measure_abbreviation",
            table: "units_of_measure",
            column: "abbreviation",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_units_of_measure_name",
            table: "units_of_measure",
            column: "name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "item_categories");

        migrationBuilder.DropTable(
            name: "stores_settings");

        migrationBuilder.DropTable(
            name: "sublocations");

        migrationBuilder.DropTable(
            name: "suppliers");

        migrationBuilder.DropTable(
            name: "units_of_measure");

        migrationBuilder.DropTable(
            name: "locations");
    }
}
