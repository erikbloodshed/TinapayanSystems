using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanRMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20270101013448_StagesToFolders : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "stage",
            table: "products",
            type: "character varying(30)",
            maxLength: 30,
            nullable: false,
            defaultValue: "Production",
            collation: "case_insensitive",
            oldClrType: typeof(string),
            oldType: "character varying(30)",
            oldMaxLength: 30,
            oldDefaultValue: "Production");

        migrationBuilder.AlterColumn<string>(
            name: "stage",
            table: "product_folders",
            type: "character varying(30)",
            maxLength: 30,
            nullable: false,
            defaultValue: "Production",
            collation: "case_insensitive",
            oldClrType: typeof(string),
            oldType: "character varying(30)",
            oldMaxLength: 30);

        migrationBuilder.AlterColumn<string>(
            name: "new_product_stage",
            table: "costing_defaults",
            type: "character varying(30)",
            maxLength: 30,
            nullable: false,
            defaultValue: "Production",
            collation: "case_insensitive",
            oldClrType: typeof(string),
            oldType: "character varying(30)",
            oldMaxLength: 30,
            oldDefaultValue: "Production");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "stage",
            table: "products",
            type: "character varying(30)",
            maxLength: 30,
            nullable: false,
            defaultValue: "Production",
            oldClrType: typeof(string),
            oldType: "character varying(30)",
            oldMaxLength: 30,
            oldDefaultValue: "Production",
            oldCollation: "case_insensitive");

        migrationBuilder.AlterColumn<string>(
            name: "stage",
            table: "product_folders",
            type: "character varying(30)",
            maxLength: 30,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(30)",
            oldMaxLength: 30,
            oldDefaultValue: "Production",
            oldCollation: "case_insensitive");

        migrationBuilder.AlterColumn<string>(
            name: "new_product_stage",
            table: "costing_defaults",
            type: "character varying(30)",
            maxLength: 30,
            nullable: false,
            defaultValue: "Production",
            oldClrType: typeof(string),
            oldType: "character varying(30)",
            oldMaxLength: 30,
            oldDefaultValue: "Production",
            oldCollation: "case_insensitive");
    }
}
