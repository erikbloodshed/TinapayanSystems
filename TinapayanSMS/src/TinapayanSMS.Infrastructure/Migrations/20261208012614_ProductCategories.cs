using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanSMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261208012614_ProductCategories : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "product_categories",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false, collation: "case_insensitive"),
                code_format = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true, collation: "case_insensitive")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_product_categories", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_product_categories_name",
            table: "product_categories",
            column: "name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "product_categories");
    }
}
