using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanBMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261207031355_AddSavedBatches : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "saved_batches",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                rms_sub_assembly_id = table.Column<int>(type: "integer", nullable: false),
                mix_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                multiplier = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_saved_batches", x => x.id);
                table.CheckConstraint("ck_saved_batches_multiplier", "multiplier > 0");
            });

        migrationBuilder.CreateTable(
            name: "saved_batch_members",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                saved_batch_id = table.Column<int>(type: "integer", nullable: false),
                rms_sub_assembly_id = table.Column<int>(type: "integer", nullable: false),
                rms_product_id = table.Column<int>(type: "integer", nullable: false),
                product_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_saved_batch_members", x => x.id);
                table.ForeignKey(
                    name: "fk_saved_batch_members_saved_batches_saved_batch_id",
                    column: x => x.saved_batch_id,
                    principalTable: "saved_batches",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_saved_batch_members_rms_sub_assembly_id_rms_product_id",
            table: "saved_batch_members",
            columns: new[] { "rms_sub_assembly_id", "rms_product_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_saved_batch_members_saved_batch_id",
            table: "saved_batch_members",
            column: "saved_batch_id");

        migrationBuilder.CreateIndex(
            name: "ix_saved_batches_name",
            table: "saved_batches",
            column: "name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "saved_batch_members");

        migrationBuilder.DropTable(
            name: "saved_batches");
    }
}
