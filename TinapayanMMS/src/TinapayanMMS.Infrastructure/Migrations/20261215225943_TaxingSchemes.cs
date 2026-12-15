using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261215225943_TaxingSchemes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "taxing_scheme_id",
            table: "suppliers",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "tax_name",
            table: "purchase_orders",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "",
            collation: "case_insensitive");

        migrationBuilder.AddColumn<int>(
            name: "taxing_scheme_id",
            table: "purchase_orders",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "taxing_schemes",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive"),
                tax_name = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                rate = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_taxing_schemes", x => x.id);
                table.CheckConstraint("CK_TaxingSchemes_Rate", "rate BETWEEN 0 AND 100");
            });

        migrationBuilder.InsertData(
            table: "taxing_schemes",
            columns: new[] { "id", "is_active", "name", "rate", "tax_name" },
            values: new object[,]
            {
                { 1, true, "VAT", 12m, "VAT" },
                { 2, true, "No Tax", 0m, "Tax" }
            });

        migrationBuilder.CreateIndex(
            name: "ix_suppliers_taxing_scheme_id",
            table: "suppliers",
            column: "taxing_scheme_id");

        migrationBuilder.CreateIndex(
            name: "ix_purchase_orders_taxing_scheme_id",
            table: "purchase_orders",
            column: "taxing_scheme_id");

        migrationBuilder.CreateIndex(
            name: "ix_taxing_schemes_name",
            table: "taxing_schemes",
            column: "name",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "fk_purchase_orders_taxing_schemes_taxing_scheme_id",
            table: "purchase_orders",
            column: "taxing_scheme_id",
            principalTable: "taxing_schemes",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_suppliers_taxing_schemes_taxing_scheme_id",
            table: "suppliers",
            column: "taxing_scheme_id",
            principalTable: "taxing_schemes",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        // Written by hand, the one exception to migrations coming only from `dotnet ef migrations add` (docs/adr/0042): what
        // the columns dropped below said is carried into the taxing schemes before they go. The VAT scheme takes Settings'
        // rate where a row was saved, 0% included, as orders were taxed at it; a VAT-registered supplier is on VAT, any other
        // on No Tax; an order with no taxed line is on No Tax at 0%, its total as it was, and one with a taxed line on VAT at
        // the rate it kept. One that mixed taxed and untaxed lines now taxes them all: its total changes (the shop's
        // database had none).
        migrationBuilder.Sql(
            """
            UPDATE taxing_schemes SET rate = s.tax_rate FROM stores_settings s WHERE taxing_schemes.id = 1;
            UPDATE suppliers SET taxing_scheme_id = CASE WHEN is_vat_registered THEN 1 ELSE 2 END;
            UPDATE purchase_orders o
               SET taxing_scheme_id = CASE WHEN t.taxed THEN 1 ELSE 2 END,
                   tax_name = CASE WHEN t.taxed THEN 'VAT' ELSE 'Tax' END,
                   tax_rate = CASE WHEN t.taxed THEN o.tax_rate ELSE 0 END
              FROM (SELECT p.id, EXISTS (SELECT 1 FROM purchase_order_lines l WHERE l.purchase_order_id = p.id AND l.is_taxable) AS taxed
                      FROM purchase_orders p) t
             WHERE t.id = o.id;
            """);

        migrationBuilder.DropCheckConstraint(
            name: "CK_StoresSettings_TaxRate",
            table: "stores_settings");

        migrationBuilder.DropColumn(
            name: "is_vat_registered",
            table: "suppliers");

        migrationBuilder.DropColumn(
            name: "taxed_exception",
            table: "supplier_items");

        migrationBuilder.DropColumn(
            name: "tax_rate",
            table: "stores_settings");

        migrationBuilder.DropColumn(
            name: "is_taxable",
            table: "purchase_order_lines");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_purchase_orders_taxing_schemes_taxing_scheme_id",
            table: "purchase_orders");

        migrationBuilder.DropForeignKey(
            name: "fk_suppliers_taxing_schemes_taxing_scheme_id",
            table: "suppliers");

        migrationBuilder.DropTable(
            name: "taxing_schemes");

        migrationBuilder.DropIndex(
            name: "ix_suppliers_taxing_scheme_id",
            table: "suppliers");

        migrationBuilder.DropIndex(
            name: "ix_purchase_orders_taxing_scheme_id",
            table: "purchase_orders");

        migrationBuilder.DropColumn(
            name: "taxing_scheme_id",
            table: "suppliers");

        migrationBuilder.DropColumn(
            name: "tax_name",
            table: "purchase_orders");

        migrationBuilder.DropColumn(
            name: "taxing_scheme_id",
            table: "purchase_orders");

        migrationBuilder.AddColumn<bool>(
            name: "is_vat_registered",
            table: "suppliers",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "taxed_exception",
            table: "supplier_items",
            type: "boolean",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "tax_rate",
            table: "stores_settings",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<bool>(
            name: "is_taxable",
            table: "purchase_order_lines",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddCheckConstraint(
            name: "CK_StoresSettings_TaxRate",
            table: "stores_settings",
            sql: "tax_rate BETWEEN 0 AND 100");
    }
}
