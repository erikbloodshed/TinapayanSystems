using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanSMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261207082804_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:CollationDefinition:case_insensitive", "und-u-ks-level2,und-u-ks-level2,icu,False")
            .Annotation("Npgsql:CollationSchemasResolved", true);

        migrationBuilder.CreateTable(
            name: "access_settings",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                password_hash = table.Column<byte[]>(type: "bytea", nullable: true),
                password_salt = table.Column<byte[]>(type: "bytea", nullable: true),
                password_iterations = table.Column<int>(type: "integer", nullable: false),
                password_changed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                auto_lock_minutes = table.Column<int>(type: "integer", nullable: false, defaultValue: 15)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_access_settings", x => x.id);
                table.CheckConstraint("ck_access_settings_auto_lock_minutes", "auto_lock_minutes >= 0 AND auto_lock_minutes <= 240");
                table.CheckConstraint("ck_access_settings_one_row", "id = 1");
                table.CheckConstraint("ck_access_settings_password_whole", "(password_hash IS NULL AND password_salt IS NULL) OR (password_hash IS NOT NULL AND password_salt IS NOT NULL AND password_iterations > 0)");
            });

        migrationBuilder.CreateTable(
            name: "customers",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false, collation: "case_insensitive"),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                tin = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "case_insensitive"),
                business_style = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true, collation: "case_insensitive"),
                address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                contact_person = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                phone = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                email = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                vat_treatment = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                withholding_tax_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                payment_terms_days = table.Column<int>(type: "integer", nullable: false),
                credit_limit = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                sc_pwd_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                sc_pwd_id_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                notes = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_customers", x => x.id);
                table.CheckConstraint("ck_customers_credit_limit", "credit_limit IS NULL OR credit_limit >= 0");
                table.CheckConstraint("ck_customers_payment_terms_days", "payment_terms_days BETWEEN 0 AND 365");
                table.CheckConstraint("ck_customers_withholding_tax_percent", "withholding_tax_percent BETWEEN 0 AND 15");
            });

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
                table.CheckConstraint("ck_form_series_next", "next >= 1");
            });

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
                type_size = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "Normal")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_print_settings", x => x.id);
                table.CheckConstraint("ck_print_settings_logo_size", "logo IS NULL OR octet_length(logo) <= 524288");
                table.CheckConstraint("ck_print_settings_logo_whole", "(logo IS NULL AND logo_content_type IS NULL) OR (logo IS NOT NULL AND logo_content_type IS NOT NULL AND logo_content_type IN ('image/png', 'image/jpeg'))");
                table.CheckConstraint("ck_print_settings_margins", "margins IN ('Normal', 'Narrow', 'Wide')");
                table.CheckConstraint("ck_print_settings_one_row", "id = 1");
                table.CheckConstraint("ck_print_settings_orientation", "orientation IN ('Portrait', 'Landscape')");
                table.CheckConstraint("ck_print_settings_paper_size", "paper_size IN ('A4', 'Letter', 'LongBond', 'Legal')");
                table.CheckConstraint("ck_print_settings_type_size", "type_size IN ('Normal', 'Compact', 'Large')");
            });

        migrationBuilder.CreateTable(
            name: "products",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, collation: "case_insensitive"),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false, collation: "case_insensitive"),
                category = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true, collation: "case_insensitive"),
                unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                is_vatable = table.Column<bool>(type: "boolean", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                rms_product_id = table.Column<int>(type: "integer", nullable: true),
                notes = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_products", x => x.id);
                table.CheckConstraint("ck_products_price", "price >= 0");
                table.CheckConstraint("ck_products_rms_product_id", "rms_product_id IS NULL OR rms_product_id > 0");
            });

        migrationBuilder.CreateTable(
            name: "sales_settings",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                vat_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                sc_pwd_discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sales_settings", x => x.id);
                table.CheckConstraint("ck_sales_settings_one_row", "id = 1");
                table.CheckConstraint("ck_sales_settings_rates", "vat_percent BETWEEN 0 AND 100 AND sc_pwd_discount_percent BETWEEN 0 AND 100");
            });

        migrationBuilder.CreateTable(
            name: "sales_orders",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                order_date = table.Column<DateOnly>(type: "date", nullable: false),
                needed_on = table.Column<DateOnly>(type: "date", nullable: false),
                needed_at = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                fulfillment = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                delivery_address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                customer_id = table.Column<int>(type: "integer", nullable: false),
                customer_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false, collation: "case_insensitive"),
                customer_tin = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "case_insensitive"),
                customer_address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                customer_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                vat_treatment = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                vat_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                sc_pwd_discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                withholding_tax_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                order_discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                sc_pwd_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                sc_pwd_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                sc_pwd_id_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                payment_terms_days = table.Column<int>(type: "integer", nullable: false),
                notes = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                changed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                confirmed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                completed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                cancelled_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                cancel_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                totals_amount_due = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                totals_discount_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                totals_gross_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                totals_less_vat_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                totals_sc_pwd_discount_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                totals_total_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                totals_vat_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                totals_vat_exempt_sales = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                totals_vatable_sales = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                totals_withholding_tax_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                totals_zero_rated_sales = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sales_orders", x => x.id);
                table.CheckConstraint("ck_sales_orders_cancelled", "(status = 'Cancelled') = (cancelled_at IS NOT NULL)");
                table.CheckConstraint("ck_sales_orders_rates", "vat_percent BETWEEN 0 AND 100 AND sc_pwd_discount_percent BETWEEN 0 AND 100 AND withholding_tax_percent BETWEEN 0 AND 15 AND order_discount_percent BETWEEN 0 AND 100");
                table.ForeignKey(
                    name: "fk_sales_orders_customers_customer_id",
                    column: x => x.customer_id,
                    principalTable: "customers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "customer_prices",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                customer_id = table.Column<int>(type: "integer", nullable: false),
                product_id = table.Column<int>(type: "integer", nullable: false),
                price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_customer_prices", x => x.id);
                table.CheckConstraint("ck_customer_prices_price", "price >= 0");
                table.ForeignKey(
                    name: "fk_customer_prices_customers_customer_id",
                    column: x => x.customer_id,
                    principalTable: "customers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_customer_prices_products_product_id",
                    column: x => x.product_id,
                    principalTable: "products",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "sales_order_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                sales_order_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                product_id = table.Column<int>(type: "integer", nullable: false),
                product_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, collation: "case_insensitive"),
                product_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false, collation: "case_insensitive"),
                unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "case_insensitive"),
                rms_product_id = table.Column<int>(type: "integer", nullable: true),
                is_vatable = table.Column<bool>(type: "boolean", nullable: false),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                is_sc_pwd = table.Column<bool>(type: "boolean", nullable: false),
                amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sales_order_lines", x => x.id);
                table.CheckConstraint("ck_sales_order_lines_discount", "discount_percent BETWEEN 0 AND 100 AND (NOT is_sc_pwd OR discount_percent = 0)");
                table.CheckConstraint("ck_sales_order_lines_quantity", "quantity > 0");
                table.CheckConstraint("ck_sales_order_lines_unit_price", "unit_price >= 0");
                table.ForeignKey(
                    name: "fk_sales_order_lines_products_product_id",
                    column: x => x.product_id,
                    principalTable: "products",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_sales_order_lines_sales_orders_sales_order_id",
                    column: x => x.sales_order_id,
                    principalTable: "sales_orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_customer_prices_customer_id_product_id",
            table: "customer_prices",
            columns: new[] { "customer_id", "product_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_customer_prices_product_id",
            table: "customer_prices",
            column: "product_id");

        migrationBuilder.CreateIndex(
            name: "ix_customers_code",
            table: "customers",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_customers_name",
            table: "customers",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_products_code",
            table: "products",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_products_name",
            table: "products",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_products_rms_product_id",
            table: "products",
            column: "rms_product_id");

        migrationBuilder.CreateIndex(
            name: "ix_sales_order_lines_product_id",
            table: "sales_order_lines",
            column: "product_id");

        migrationBuilder.CreateIndex(
            name: "ix_sales_order_lines_sales_order_id_sort_order",
            table: "sales_order_lines",
            columns: new[] { "sales_order_id", "sort_order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_sales_orders_changed_at",
            table: "sales_orders",
            column: "changed_at");

        migrationBuilder.CreateIndex(
            name: "ix_sales_orders_customer_id",
            table: "sales_orders",
            column: "customer_id");

        migrationBuilder.CreateIndex(
            name: "ix_sales_orders_number",
            table: "sales_orders",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_sales_orders_order_date",
            table: "sales_orders",
            column: "order_date");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "access_settings");

        migrationBuilder.DropTable(
            name: "customer_prices");

        migrationBuilder.DropTable(
            name: "form_series");

        migrationBuilder.DropTable(
            name: "print_settings");

        migrationBuilder.DropTable(
            name: "sales_order_lines");

        migrationBuilder.DropTable(
            name: "sales_settings");

        migrationBuilder.DropTable(
            name: "products");

        migrationBuilder.DropTable(
            name: "sales_orders");

        migrationBuilder.DropTable(
            name: "customers");

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:CollationDefinition:case_insensitive", "und-u-ks-level2,und-u-ks-level2,icu,False")
            .OldAnnotation("Npgsql:CollationSchemasResolved", true);
    }
}
