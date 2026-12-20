using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261220145136_RetireReturnedLines : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "returned_lines");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "returned_lines",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                item_id = table.Column<int>(type: "integer", nullable: false),
                location_id = table.Column<int>(type: "integer", nullable: false),
                purchase_order_id = table.Column<int>(type: "integer", nullable: false),
                quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "case_insensitive"),
                received_line_id = table.Column<int>(type: "integer", nullable: false),
                returned_on = table.Column<DateOnly>(type: "date", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                sublocation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_returned_lines", x => x.id);
                table.CheckConstraint("CK_ReturnedLines_Quantity", "quantity > 0");
                table.ForeignKey(
                    name: "fk_returned_lines_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_returned_lines_locations_location_id",
                    column: x => x.location_id,
                    principalTable: "locations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_returned_lines_purchase_orders_purchase_order_id",
                    column: x => x.purchase_order_id,
                    principalTable: "purchase_orders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_returned_lines_received_lines_received_line_id",
                    column: x => x.received_line_id,
                    principalTable: "received_lines",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_returned_lines_item_id",
            table: "returned_lines",
            column: "item_id");

        migrationBuilder.CreateIndex(
            name: "ix_returned_lines_location_id",
            table: "returned_lines",
            column: "location_id");

        migrationBuilder.CreateIndex(
            name: "ix_returned_lines_purchase_order_id",
            table: "returned_lines",
            column: "purchase_order_id");

        migrationBuilder.CreateIndex(
            name: "ix_returned_lines_received_line_id",
            table: "returned_lines",
            column: "received_line_id");
    }
}
