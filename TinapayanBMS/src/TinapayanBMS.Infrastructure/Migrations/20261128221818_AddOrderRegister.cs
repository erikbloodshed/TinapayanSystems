using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanBMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261128221818_AddOrderRegister : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "order_settings",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false),
                cut_off_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_order_settings", x => x.id);
                table.CheckConstraint("ck_order_settings_one_row", "id = 1");
            });

        migrationBuilder.CreateTable(
            name: "product_rules",
            columns: table => new
            {
                rms_product_id = table.Column<int>(type: "integer", nullable: false),
                cached_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                minimum_notice_hours = table.Column<int>(type: "integer", nullable: true),
                daily_capacity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                is_high_risk = table.Column<bool>(type: "boolean", nullable: false),
                max_hours_to_customer = table.Column<int>(type: "integer", nullable: true),
                max_per_day = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                chiller_space = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                holding_temperature = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                transport_needs = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                storage_instructions = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_product_rules", x => x.rms_product_id);
                table.CheckConstraint("ck_product_rules_daily_capacity", "daily_capacity IS NULL OR daily_capacity > 0");
                table.CheckConstraint("ck_product_rules_max_hours_to_customer", "max_hours_to_customer IS NULL OR (max_hours_to_customer >= 1 AND max_hours_to_customer <= 8784)");
                table.CheckConstraint("ck_product_rules_max_per_day", "max_per_day IS NULL OR max_per_day > 0");
                table.CheckConstraint("ck_product_rules_minimum_notice_hours", "minimum_notice_hours IS NULL OR (minimum_notice_hours >= 0 AND minimum_notice_hours <= 8784)");
            });

        migrationBuilder.CreateTable(
            name: "stores",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false, collation: "case_insensitive"),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stores", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "standing_orders",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                store_id = table.Column<int>(type: "integer", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                days = table.Column<int>(type: "integer", nullable: false),
                start_date = table.Column<DateOnly>(type: "date", nullable: false),
                end_date = table.Column<DateOnly>(type: "date", nullable: true),
                fulfillment = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                needed_at = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_standing_orders", x => x.id);
                table.CheckConstraint("ck_standing_orders_dates", "end_date IS NULL OR end_date >= start_date");
                table.CheckConstraint("ck_standing_orders_days", "days > 0");
                table.ForeignKey(
                    name: "fk_standing_orders_stores_store_id",
                    column: x => x.store_id,
                    principalTable: "stores",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "production_orders",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                store_id = table.Column<int>(type: "integer", nullable: false),
                order_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false, collation: "case_insensitive"),
                customer_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                received_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                needed_on = table.Column<DateOnly>(type: "date", nullable: false),
                needed_at = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                fulfillment = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                alternative_offered = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                not_accepted_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                accepted_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                closed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                qa_decision = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                qa_conditions = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                qa_decided_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "case_insensitive"),
                change_of_order_id = table.Column<int>(type: "integer", nullable: true),
                standing_order_id = table.Column<int>(type: "integer", nullable: true),
                notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "case_insensitive"),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_production_orders", x => x.id);
                table.ForeignKey(
                    name: "fk_production_orders_production_orders_change_of_order_id",
                    column: x => x.change_of_order_id,
                    principalTable: "production_orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_production_orders_standing_orders_standing_order_id",
                    column: x => x.standing_order_id,
                    principalTable: "standing_orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_production_orders_stores_store_id",
                    column: x => x.store_id,
                    principalTable: "stores",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "standing_order_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                standing_order_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                product_id = table.Column<int>(type: "integer", nullable: false),
                product_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_standing_order_lines", x => x.id);
                table.CheckConstraint("ck_standing_order_lines_quantity", "quantity > 0");
                table.ForeignKey(
                    name: "fk_standing_order_lines_standing_orders_standing_order_id",
                    column: x => x.standing_order_id,
                    principalTable: "standing_orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "production_order_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                production_order_id = table.Column<int>(type: "integer", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                product_id = table.Column<int>(type: "integer", nullable: false),
                product_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_production_order_lines", x => x.id);
                table.CheckConstraint("ck_production_order_lines_quantity", "quantity > 0");
                table.ForeignKey(
                    name: "fk_production_order_lines_production_orders_production_order_id",
                    column: x => x.production_order_id,
                    principalTable: "production_orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            table: "stores",
            columns: new[] { "id", "is_active", "name" },
            values: new object[] { 1, true, "Main Store" });

        migrationBuilder.CreateIndex(
            name: "ix_production_order_lines_production_order_id_sort_order",
            table: "production_order_lines",
            columns: new[] { "production_order_id", "sort_order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_production_orders_change_of_order_id",
            table: "production_orders",
            column: "change_of_order_id");

        migrationBuilder.CreateIndex(
            name: "ix_production_orders_needed_on",
            table: "production_orders",
            column: "needed_on");

        migrationBuilder.CreateIndex(
            name: "ix_production_orders_standing_order_id_needed_on",
            table: "production_orders",
            columns: new[] { "standing_order_id", "needed_on" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_production_orders_store_id_order_number",
            table: "production_orders",
            columns: new[] { "store_id", "order_number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_standing_order_lines_standing_order_id_sort_order",
            table: "standing_order_lines",
            columns: new[] { "standing_order_id", "sort_order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_standing_orders_name",
            table: "standing_orders",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_standing_orders_store_id",
            table: "standing_orders",
            column: "store_id");

        migrationBuilder.CreateIndex(
            name: "ix_stores_name",
            table: "stores",
            column: "name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "order_settings");

        migrationBuilder.DropTable(
            name: "product_rules");

        migrationBuilder.DropTable(
            name: "production_order_lines");

        migrationBuilder.DropTable(
            name: "standing_order_lines");

        migrationBuilder.DropTable(
            name: "production_orders");

        migrationBuilder.DropTable(
            name: "standing_orders");

        migrationBuilder.DropTable(
            name: "stores");
    }
}
