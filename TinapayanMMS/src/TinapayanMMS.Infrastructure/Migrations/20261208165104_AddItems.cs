using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261208165104_AddItems : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "items",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, collation: "case_insensitive"),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                category_id = table.Column<int>(type: "integer", nullable: true),
                standard_unit_id = table.Column<int>(type: "integer", nullable: false),
                purchasing_unit_id = table.Column<int>(type: "integer", nullable: true),
                purchasing_factor = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                issuing_unit_id = table.Column<int>(type: "integer", nullable: true),
                issuing_factor = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                reorder_point = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                reorder_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                preferred_supplier_id = table.Column<int>(type: "integer", nullable: true),
                last_supplier_id = table.Column<int>(type: "integer", nullable: true),
                default_location_id = table.Column<int>(type: "integer", nullable: true),
                default_sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                tracks_expiry = table.Column<bool>(type: "boolean", nullable: false),
                shelf_life_days = table.Column<int>(type: "integer", nullable: true),
                remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                rms_material_id = table.Column<int>(type: "integer", nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_items", x => x.id);
                table.CheckConstraint("CK_Items_IssuingFactor", "(issuing_unit_id IS NULL) = (issuing_factor IS NULL) AND (issuing_factor IS NULL OR issuing_factor > 0)");
                table.CheckConstraint("CK_Items_PurchasingFactor", "(purchasing_unit_id IS NULL) = (purchasing_factor IS NULL) AND (purchasing_factor IS NULL OR purchasing_factor > 0)");
                table.CheckConstraint("CK_Items_Reorder", "(reorder_point IS NULL OR reorder_point >= 0) AND (reorder_quantity IS NULL OR reorder_quantity >= 0)");
                table.ForeignKey(
                    name: "fk_items_item_categories_category_id",
                    column: x => x.category_id,
                    principalTable: "item_categories",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_items_locations_default_location_id",
                    column: x => x.default_location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_items_suppliers_last_supplier_id",
                    column: x => x.last_supplier_id,
                    principalTable: "suppliers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_items_suppliers_preferred_supplier_id",
                    column: x => x.preferred_supplier_id,
                    principalTable: "suppliers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_items_units_of_measure_issuing_unit_id",
                    column: x => x.issuing_unit_id,
                    principalTable: "units_of_measure",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_items_units_of_measure_purchasing_unit_id",
                    column: x => x.purchasing_unit_id,
                    principalTable: "units_of_measure",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_items_units_of_measure_standard_unit_id",
                    column: x => x.standard_unit_id,
                    principalTable: "units_of_measure",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "rms_settings",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                address = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                api_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rms_settings", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "supplier_items",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                item_id = table.Column<int>(type: "integer", nullable: false),
                supplier_id = table.Column<int>(type: "integer", nullable: false),
                supplier_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "case_insensitive"),
                pack_unit_id = table.Column<int>(type: "integer", nullable: true),
                pack_factor = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                last_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                lead_time_days = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_supplier_items", x => x.id);
                table.CheckConstraint("CK_SupplierItems_Pack", "(pack_unit_id IS NULL) = (pack_factor IS NULL) AND (pack_factor IS NULL OR pack_factor > 0)");
                table.ForeignKey(
                    name: "fk_supplier_items_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_supplier_items_suppliers_supplier_id",
                    column: x => x.supplier_id,
                    principalTable: "suppliers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_supplier_items_units_of_measure_pack_unit_id",
                    column: x => x.pack_unit_id,
                    principalTable: "units_of_measure",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_items_category_id",
            table: "items",
            column: "category_id");

        migrationBuilder.CreateIndex(
            name: "ix_items_code",
            table: "items",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_items_default_location_id",
            table: "items",
            column: "default_location_id");

        migrationBuilder.CreateIndex(
            name: "ix_items_issuing_unit_id",
            table: "items",
            column: "issuing_unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_items_last_supplier_id",
            table: "items",
            column: "last_supplier_id");

        migrationBuilder.CreateIndex(
            name: "ix_items_name",
            table: "items",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_items_preferred_supplier_id",
            table: "items",
            column: "preferred_supplier_id");

        migrationBuilder.CreateIndex(
            name: "ix_items_purchasing_unit_id",
            table: "items",
            column: "purchasing_unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_items_rms_material_id",
            table: "items",
            column: "rms_material_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_items_standard_unit_id",
            table: "items",
            column: "standard_unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_supplier_items_item_id",
            table: "supplier_items",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_supplier_items_pack_unit_id",
            table: "supplier_items",
            column: "pack_unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_supplier_items_supplier_id_item_id",
            table: "supplier_items",
            columns: new[] { "supplier_id", "item_id" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "rms_settings");

        migrationBuilder.DropTable(
            name: "supplier_items");

        migrationBuilder.DropTable(
            name: "items");
    }
}
