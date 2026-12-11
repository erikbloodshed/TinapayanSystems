using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanRMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261202075150_ProductTags : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "product_tags",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_product_tags", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "product_tag_links",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                product_id = table.Column<int>(type: "integer", nullable: false),
                tag_id = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_product_tag_links", x => x.id);
                table.ForeignKey(
                    name: "fk_product_tag_links_product_tags_tag_id",
                    column: x => x.tag_id,
                    principalTable: "product_tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_product_tag_links_products_product_id",
                    column: x => x.product_id,
                    principalTable: "products",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_product_tag_links_product_id_tag_id",
            table: "product_tag_links",
            columns: new[] { "product_id", "tag_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_product_tag_links_tag_id",
            table: "product_tag_links",
            column: "tag_id");

        migrationBuilder.CreateIndex(
            name: "ix_product_tags_name",
            table: "product_tags",
            column: "name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "product_tag_links");

        migrationBuilder.DropTable(
            name: "product_tags");
    }
}
