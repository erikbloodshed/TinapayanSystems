using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TinapayanMMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261209124009_ReplaceJobOrderWithDepartment : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_stores_returns_job_order",
            table: "stores_returns");

        migrationBuilder.DropIndex(
            name: "ix_stock_movements_job_order",
            table: "stock_movements");

        migrationBuilder.DropIndex(
            name: "ix_requisitions_job_order",
            table: "requisitions");

        migrationBuilder.DropIndex(
            name: "ix_releases_job_order",
            table: "releases");

        migrationBuilder.DropColumn(
            name: "job_order",
            table: "stores_returns");

        migrationBuilder.DropColumn(
            name: "job_order",
            table: "stock_movements");

        migrationBuilder.DropColumn(
            name: "job_order",
            table: "requisitions");

        migrationBuilder.DropColumn(
            name: "job_order",
            table: "releases");

        migrationBuilder.AddColumn<int>(
            name: "department_id",
            table: "stores_returns",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "department_id",
            table: "stock_movements",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "department_id",
            table: "requisitions",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "department_id",
            table: "releases",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateTable(
            name: "departments",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false, collation: "case_insensitive"),
                is_active = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_departments", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_stores_returns_department_id",
            table: "stores_returns",
            column: "department_id");

        migrationBuilder.CreateIndex(
            name: "ix_stock_movements_department_id",
            table: "stock_movements",
            column: "department_id");

        migrationBuilder.CreateIndex(
            name: "ix_requisitions_department_id",
            table: "requisitions",
            column: "department_id");

        migrationBuilder.CreateIndex(
            name: "ix_releases_department_id",
            table: "releases",
            column: "department_id");

        migrationBuilder.CreateIndex(
            name: "ix_departments_name",
            table: "departments",
            column: "name",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "fk_releases_departments_department_id",
            table: "releases",
            column: "department_id",
            principalTable: "departments",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_requisitions_departments_department_id",
            table: "requisitions",
            column: "department_id",
            principalTable: "departments",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_stock_movements_departments_department_id",
            table: "stock_movements",
            column: "department_id",
            principalTable: "departments",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_stores_returns_departments_department_id",
            table: "stores_returns",
            column: "department_id",
            principalTable: "departments",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_releases_departments_department_id",
            table: "releases");

        migrationBuilder.DropForeignKey(
            name: "fk_requisitions_departments_department_id",
            table: "requisitions");

        migrationBuilder.DropForeignKey(
            name: "fk_stock_movements_departments_department_id",
            table: "stock_movements");

        migrationBuilder.DropForeignKey(
            name: "fk_stores_returns_departments_department_id",
            table: "stores_returns");

        migrationBuilder.DropTable(
            name: "departments");

        migrationBuilder.DropIndex(
            name: "ix_stores_returns_department_id",
            table: "stores_returns");

        migrationBuilder.DropIndex(
            name: "ix_stock_movements_department_id",
            table: "stock_movements");

        migrationBuilder.DropIndex(
            name: "ix_requisitions_department_id",
            table: "requisitions");

        migrationBuilder.DropIndex(
            name: "ix_releases_department_id",
            table: "releases");

        migrationBuilder.DropColumn(
            name: "department_id",
            table: "stores_returns");

        migrationBuilder.DropColumn(
            name: "department_id",
            table: "stock_movements");

        migrationBuilder.DropColumn(
            name: "department_id",
            table: "requisitions");

        migrationBuilder.DropColumn(
            name: "department_id",
            table: "releases");

        migrationBuilder.AddColumn<string>(
            name: "job_order",
            table: "stores_returns",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            defaultValue: "",
            collation: "case_insensitive");

        migrationBuilder.AddColumn<string>(
            name: "job_order",
            table: "stock_movements",
            type: "character varying(50)",
            maxLength: 50,
            nullable: true,
            collation: "case_insensitive");

        migrationBuilder.AddColumn<string>(
            name: "job_order",
            table: "requisitions",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            defaultValue: "",
            collation: "case_insensitive");

        migrationBuilder.AddColumn<string>(
            name: "job_order",
            table: "releases",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            defaultValue: "",
            collation: "case_insensitive");

        migrationBuilder.CreateIndex(
            name: "ix_stores_returns_job_order",
            table: "stores_returns",
            column: "job_order");

        migrationBuilder.CreateIndex(
            name: "ix_stock_movements_job_order",
            table: "stock_movements",
            column: "job_order");

        migrationBuilder.CreateIndex(
            name: "ix_requisitions_job_order",
            table: "requisitions",
            column: "job_order");

        migrationBuilder.CreateIndex(
            name: "ix_releases_job_order",
            table: "releases",
            column: "job_order");
    }
}
