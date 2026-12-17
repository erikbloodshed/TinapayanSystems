using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261217064440_ItemUnitChanges : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "item_unit_changes",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                item_id = table.Column<int>(type: "integer", nullable: false),
                from_unit_id = table.Column<int>(type: "integer", nullable: false),
                to_unit_id = table.Column<int>(type: "integer", nullable: false),
                per_old = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                changed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                changed_by_user_id = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_item_unit_changes", x => x.id);
                table.CheckConstraint("CK_ItemUnitChanges_PerOld", "per_old > 0");
                table.ForeignKey(
                    name: "fk_item_unit_changes_items_item_id",
                    column: x => x.item_id,
                    principalTable: "items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_item_unit_changes_units_of_measure_from_unit_id",
                    column: x => x.from_unit_id,
                    principalTable: "units_of_measure",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_item_unit_changes_units_of_measure_to_unit_id",
                    column: x => x.to_unit_id,
                    principalTable: "units_of_measure",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_item_unit_changes_users_changed_by_user_id",
                    column: x => x.changed_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_item_unit_changes_changed_by_user_id",
            table: "item_unit_changes",
            column: "changed_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_item_unit_changes_from_unit_id",
            table: "item_unit_changes",
            column: "from_unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_item_unit_changes_item_id_changed_at",
            table: "item_unit_changes",
            columns: new[] { "item_id", "changed_at" });

        migrationBuilder.CreateIndex(
            name: "ix_item_unit_changes_to_unit_id",
            table: "item_unit_changes",
            column: "to_unit_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "item_unit_changes");
    }
}
