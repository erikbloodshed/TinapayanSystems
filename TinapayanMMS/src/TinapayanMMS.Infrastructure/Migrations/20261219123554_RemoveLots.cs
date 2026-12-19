using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261219123554_RemoveLots : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "brings_stock",
            table: "release_lines",
            type: "boolean",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<bool>(
            name: "brings_stock",
            table: "received_lines",
            type: "boolean",
            nullable: false,
            defaultValue: true);

        // Written by hand, as docs/adr/0042 first allowed (docs/adr/0049): what the lot columns dropped below said is carried
        // over before they go. Each item's stock at a place becomes one level, its lots' quantities added together; a line
        // with no lot brought or took no stock (a non-stocked item's, docs/adr/0047); and a count sheet still open or under
        // way has one line an item a place, its lots' snapshots and counts added together (a count still to be typed on
        // any of them leaves the merged line's to be typed). Stock moved before stays in the movement log, by place.
        migrationBuilder.Sql(
            """
            UPDATE received_lines SET brings_stock = lot_id IS NOT NULL;
            UPDATE release_lines SET brings_stock = lot_id IS NOT NULL;

            UPDATE stock_levels l
               SET quantity = m.quantity
              FROM (SELECT MIN(id) AS id, SUM(quantity) AS quantity
                      FROM stock_levels
                     GROUP BY item_id, location_id, sublocation) m
             WHERE l.id = m.id;
            DELETE FROM stock_levels l
             WHERE EXISTS (SELECT 1 FROM stock_levels k
                            WHERE k.item_id = l.item_id AND k.location_id = l.location_id
                              AND k.sublocation = l.sublocation AND k.id < l.id);

            UPDATE count_sheet_lines c
               SET snapshot = m.snapshot, counted = m.counted
              FROM (SELECT MIN(l.id) AS id,
                           CASE WHEN COUNT(l.snapshot) = COUNT(*) THEN SUM(l.snapshot) END AS snapshot,
                           CASE WHEN COUNT(l.counted) = COUNT(*) THEN SUM(l.counted) END AS counted
                      FROM count_sheet_lines l
                      JOIN count_sheets s ON s.id = l.count_sheet_id
                     WHERE s.status IN ('Open', 'InProgress')
                     GROUP BY l.count_sheet_id, l.item_id, l.location_id, l.sublocation) m
             WHERE c.id = m.id;
            DELETE FROM count_sheet_lines l
             USING count_sheets s
             WHERE s.id = l.count_sheet_id AND s.status IN ('Open', 'InProgress')
               AND EXISTS (SELECT 1 FROM count_sheet_lines k
                            WHERE k.count_sheet_id = l.count_sheet_id AND k.item_id = l.item_id
                              AND k.location_id = l.location_id AND k.sublocation = l.sublocation AND k.id < l.id);
            """);

        migrationBuilder.DropForeignKey(
            name: "fk_count_sheet_lines_stock_lots_lot_id",
            table: "count_sheet_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_received_lines_stock_lots_lot_id",
            table: "received_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_release_lines_stock_lots_lot_id",
            table: "release_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_returned_lines_stock_lots_lot_id",
            table: "returned_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_stock_adjustment_lines_stock_lots_lot_id",
            table: "stock_adjustment_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_stock_levels_stock_lots_lot_id",
            table: "stock_levels");

        migrationBuilder.DropForeignKey(
            name: "fk_stock_movements_stock_lots_lot_id",
            table: "stock_movements");

        migrationBuilder.DropForeignKey(
            name: "fk_stock_transfer_lines_stock_lots_lot_id",
            table: "stock_transfer_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_stores_return_lines_stock_lots_lot_id",
            table: "stores_return_lines");

        migrationBuilder.DropTable(
            name: "stock_lots");

        migrationBuilder.DropCheckConstraint(
            name: "CK_StoresSettings_NearExpiryDays",
            table: "stores_settings");

        migrationBuilder.DropIndex(
            name: "ix_stores_return_lines_lot_id",
            table: "stores_return_lines");

        migrationBuilder.DropIndex(
            name: "ix_stock_transfer_lines_lot_id",
            table: "stock_transfer_lines");

        migrationBuilder.DropIndex(
            name: "ix_stock_movements_lot_id",
            table: "stock_movements");

        migrationBuilder.DropIndex(
            name: "ix_stock_levels_item_id_lot_id_location_id_sublocation",
            table: "stock_levels");

        migrationBuilder.DropIndex(
            name: "ix_stock_levels_lot_id",
            table: "stock_levels");

        migrationBuilder.DropIndex(
            name: "ix_stock_adjustment_lines_lot_id",
            table: "stock_adjustment_lines");

        migrationBuilder.DropIndex(
            name: "ix_returned_lines_lot_id",
            table: "returned_lines");

        migrationBuilder.DropIndex(
            name: "ix_release_lines_lot_id",
            table: "release_lines");

        migrationBuilder.DropCheckConstraint(
            name: "CK_ReleaseLines_NoStock",
            table: "release_lines");

        migrationBuilder.DropIndex(
            name: "ix_received_lines_lot_id",
            table: "received_lines");

        migrationBuilder.DropCheckConstraint(
            name: "CK_ReceivedLines_NoStock",
            table: "received_lines");

        migrationBuilder.DropIndex(
            name: "ix_count_sheet_lines_lot_id",
            table: "count_sheet_lines");

        migrationBuilder.DropColumn(
            name: "near_expiry_days",
            table: "stores_settings");

        migrationBuilder.DropColumn(
            name: "receives_expiry",
            table: "stores_settings");

        migrationBuilder.DropColumn(
            name: "receives_lot",
            table: "stores_settings");

        migrationBuilder.DropColumn(
            name: "lot_id",
            table: "stores_return_lines");

        migrationBuilder.DropColumn(
            name: "lot_id",
            table: "stock_transfer_lines");

        migrationBuilder.DropColumn(
            name: "lot_id",
            table: "stock_movements");

        migrationBuilder.DropColumn(
            name: "lot_id",
            table: "stock_levels");

        migrationBuilder.DropColumn(
            name: "expiry_date",
            table: "stock_adjustment_lines");

        migrationBuilder.DropColumn(
            name: "lot_id",
            table: "stock_adjustment_lines");

        migrationBuilder.DropColumn(
            name: "lot_number",
            table: "stock_adjustment_lines");

        migrationBuilder.DropColumn(
            name: "lot_id",
            table: "returned_lines");

        migrationBuilder.DropColumn(
            name: "lot_id",
            table: "release_lines");

        migrationBuilder.DropColumn(
            name: "expiry_date",
            table: "received_lines");

        migrationBuilder.DropColumn(
            name: "lot_id",
            table: "received_lines");

        migrationBuilder.DropColumn(
            name: "lot_number",
            table: "received_lines");

        migrationBuilder.DropColumn(
            name: "shelf_life_days",
            table: "items");

        migrationBuilder.DropColumn(
            name: "tracks_expiry",
            table: "items");

        migrationBuilder.DropColumn(
            name: "lot_id",
            table: "count_sheet_lines");

        migrationBuilder.CreateIndex(
            name: "ix_stock_levels_item_id_location_id_sublocation",
            table: "stock_levels",
            columns: new[] { "item_id", "location_id", "sublocation" },
            unique: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_ReleaseLines_NoStock",
            table: "release_lines",
            sql: "brings_stock OR sublocation = ''");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ReceivedLines_NoStock",
            table: "received_lines",
            sql: "brings_stock OR sublocation = ''");
    }

    // The lots and expiry dates this drops are gone (docs/adr/0049), and their levels merged: put back empty, every level
    // would name a lot that isn't there. A database goes back to before this only by restoring a backup taken before it.
    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException(
            "RemoveLots can't be undone: the lots and expiry dates it dropped are gone. Restore a backup taken before it instead (docs/adr/0049).");
}
