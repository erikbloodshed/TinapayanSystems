using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TinapayanRMS.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261205012207_RenameSubAssemblyToSubRecipe : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_packaging_links_sub_assemblies_linked_sub_assembly_id",
            table: "packaging_links");

        migrationBuilder.DropForeignKey(
            name: "fk_product_sub_assembly_usages_products_product_id",
            table: "product_sub_assembly_usages");

        migrationBuilder.DropForeignKey(
            name: "fk_product_sub_assembly_usages_sub_assemblies_sub_assembly_id",
            table: "product_sub_assembly_usages");

        migrationBuilder.DropForeignKey(
            name: "fk_raw_materials_sub_assemblies_sub_assembly_id",
            table: "raw_materials");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_assemblies_products_owner_product_id",
            table: "sub_assemblies");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_assemblies_sub_assembly_roles_role_id",
            table: "sub_assemblies");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_assembly_lines_raw_materials_ingredient_id",
            table: "sub_assembly_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_assembly_lines_sub_assemblies_sub_assembly_id",
            table: "sub_assembly_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_assembly_packaging_lines_raw_materials_packaging_materi",
            table: "sub_assembly_packaging_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_assembly_packaging_lines_sub_assemblies_sub_assembly_id",
            table: "sub_assembly_packaging_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_assembly_packaging_lines_units_of_measure_unit_of_measu",
            table: "sub_assembly_packaging_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_usage_add_in_lines_product_sub_assembly_usages_usage_id",
            table: "usage_add_in_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_usage_section_lines_product_sub_assembly_usages_usage_id",
            table: "usage_section_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_usage_section_lines_sub_assemblies_section_sub_assembly_id",
            table: "usage_section_lines");

        migrationBuilder.DropCheckConstraint(
            name: "CK_RawMaterials_SubAssemblyMatchesSource",
            table: "raw_materials");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PackagingLinks_BulkLinksASet",
            table: "packaging_links");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PackagingLinks_OneTarget",
            table: "packaging_links");

        migrationBuilder.DropPrimaryKey(
            name: "pk_sub_assembly_roles",
            table: "sub_assembly_roles");

        migrationBuilder.DropPrimaryKey(
            name: "pk_sub_assembly_packaging_lines",
            table: "sub_assembly_packaging_lines");

        migrationBuilder.DropCheckConstraint(
            name: "CK_SubAssemblyPackagingLines_QtyPerSet",
            table: "sub_assembly_packaging_lines");

        migrationBuilder.DropPrimaryKey(
            name: "pk_sub_assembly_lines",
            table: "sub_assembly_lines");

        migrationBuilder.DropCheckConstraint(
            name: "CK_SubAssemblyLines_Grams",
            table: "sub_assembly_lines");

        migrationBuilder.DropPrimaryKey(
            name: "pk_sub_assemblies",
            table: "sub_assemblies");

        migrationBuilder.DropPrimaryKey(
            name: "pk_product_sub_assembly_usages",
            table: "product_sub_assembly_usages");

        migrationBuilder.DropCheckConstraint(
            name: "CK_ProductSubAssemblyUsages_AuthoredValue",
            table: "product_sub_assembly_usages");

        migrationBuilder.RenameTable(
            name: "sub_assembly_roles",
            newName: "sub_recipe_roles");

        migrationBuilder.RenameTable(
            name: "sub_assembly_packaging_lines",
            newName: "sub_recipe_packaging_lines");

        migrationBuilder.RenameTable(
            name: "sub_assembly_lines",
            newName: "sub_recipe_lines");

        migrationBuilder.RenameTable(
            name: "sub_assemblies",
            newName: "sub_recipes");

        migrationBuilder.RenameTable(
            name: "product_sub_assembly_usages",
            newName: "product_sub_recipe_usages");

        migrationBuilder.RenameColumn(
            name: "section_sub_assembly_id",
            table: "usage_section_lines",
            newName: "section_sub_recipe_id");

        migrationBuilder.RenameIndex(
            name: "ix_usage_section_lines_usage_id_section_sub_assembly_id",
            table: "usage_section_lines",
            newName: "ix_usage_section_lines_usage_id_section_sub_recipe_id");

        migrationBuilder.RenameIndex(
            name: "ix_usage_section_lines_section_sub_assembly_id",
            table: "usage_section_lines",
            newName: "ix_usage_section_lines_section_sub_recipe_id");

        migrationBuilder.RenameColumn(
            name: "sub_assembly_id",
            table: "raw_materials",
            newName: "sub_recipe_id");

        migrationBuilder.RenameIndex(
            name: "ix_raw_materials_sub_assembly_id",
            table: "raw_materials",
            newName: "ix_raw_materials_sub_recipe_id");

        migrationBuilder.RenameColumn(
            name: "linked_sub_assembly_id",
            table: "packaging_links",
            newName: "linked_sub_recipe_id");

        migrationBuilder.RenameIndex(
            name: "ix_packaging_links_linked_sub_assembly_id",
            table: "packaging_links",
            newName: "ix_packaging_links_linked_sub_recipe_id");

        migrationBuilder.RenameIndex(
            name: "ix_sub_assembly_roles_name",
            table: "sub_recipe_roles",
            newName: "ix_sub_recipe_roles_name");

        migrationBuilder.RenameColumn(
            name: "sub_assembly_id",
            table: "sub_recipe_packaging_lines",
            newName: "sub_recipe_id");

        migrationBuilder.RenameIndex(
            name: "ix_sub_assembly_packaging_lines_unit_of_measure_id",
            table: "sub_recipe_packaging_lines",
            newName: "ix_sub_recipe_packaging_lines_unit_of_measure_id");

        migrationBuilder.RenameIndex(
            name: "ix_sub_assembly_packaging_lines_sub_assembly_id_packaging_mate",
            table: "sub_recipe_packaging_lines",
            newName: "ix_sub_recipe_packaging_lines_sub_recipe_id_packaging_material");

        migrationBuilder.RenameIndex(
            name: "ix_sub_assembly_packaging_lines_packaging_material_id",
            table: "sub_recipe_packaging_lines",
            newName: "ix_sub_recipe_packaging_lines_packaging_material_id");

        migrationBuilder.RenameColumn(
            name: "sub_assembly_id",
            table: "sub_recipe_lines",
            newName: "sub_recipe_id");

        migrationBuilder.RenameIndex(
            name: "ix_sub_assembly_lines_sub_assembly_id_ingredient_id",
            table: "sub_recipe_lines",
            newName: "ix_sub_recipe_lines_sub_recipe_id_ingredient_id");

        migrationBuilder.RenameIndex(
            name: "ix_sub_assembly_lines_ingredient_id",
            table: "sub_recipe_lines",
            newName: "ix_sub_recipe_lines_ingredient_id");

        migrationBuilder.RenameIndex(
            name: "ix_sub_assemblies_role_id",
            table: "sub_recipes",
            newName: "ix_sub_recipes_role_id");

        migrationBuilder.RenameIndex(
            name: "ix_sub_assemblies_owner_product_id",
            table: "sub_recipes",
            newName: "ix_sub_recipes_owner_product_id");

        migrationBuilder.RenameIndex(
            name: "ix_sub_assemblies_name",
            table: "sub_recipes",
            newName: "ix_sub_recipes_name");

        migrationBuilder.RenameColumn(
            name: "sub_assembly_id",
            table: "product_sub_recipe_usages",
            newName: "sub_recipe_id");

        migrationBuilder.RenameIndex(
            name: "ix_product_sub_assembly_usages_sub_assembly_id",
            table: "product_sub_recipe_usages",
            newName: "ix_product_sub_recipe_usages_sub_recipe_id");

        migrationBuilder.RenameIndex(
            name: "ix_product_sub_assembly_usages_product_id_sub_assembly_id",
            table: "product_sub_recipe_usages",
            newName: "ix_product_sub_recipe_usages_product_id_sub_recipe_id");

        migrationBuilder.AddPrimaryKey(
            name: "pk_sub_recipe_roles",
            table: "sub_recipe_roles",
            column: "id");

        migrationBuilder.AddPrimaryKey(
            name: "pk_sub_recipe_packaging_lines",
            table: "sub_recipe_packaging_lines",
            column: "id");

        migrationBuilder.AddPrimaryKey(
            name: "pk_sub_recipe_lines",
            table: "sub_recipe_lines",
            column: "id");

        migrationBuilder.AddPrimaryKey(
            name: "pk_sub_recipes",
            table: "sub_recipes",
            column: "id");

        migrationBuilder.AddPrimaryKey(
            name: "pk_product_sub_recipe_usages",
            table: "product_sub_recipe_usages",
            column: "id");

        migrationBuilder.AddCheckConstraint(
            name: "CK_RawMaterials_SubRecipeMatchesSource",
            table: "raw_materials",
            sql: "(source = 'Made') = (sub_recipe_id IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PackagingLinks_BulkLinksASet",
            table: "packaging_links",
            sql: "NOT is_bulk OR linked_sub_recipe_id IS NOT NULL");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PackagingLinks_OneTarget",
            table: "packaging_links",
            sql: "(linked_product_id IS NOT NULL AND linked_sub_recipe_id IS NULL) OR (linked_product_id IS NULL AND linked_sub_recipe_id IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_SubRecipePackagingLines_QtyPerSet",
            table: "sub_recipe_packaging_lines",
            sql: "qty_per_set > 0");

        migrationBuilder.AddCheckConstraint(
            name: "CK_SubRecipeLines_Grams",
            table: "sub_recipe_lines",
            sql: "grams > 0");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ProductSubRecipeUsages_AuthoredValue",
            table: "product_sub_recipe_usages",
            sql: "authored_value >= 0");

        migrationBuilder.AddForeignKey(
            name: "fk_packaging_links_sub_recipes_linked_sub_recipe_id",
            table: "packaging_links",
            column: "linked_sub_recipe_id",
            principalTable: "sub_recipes",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_product_sub_recipe_usages_products_product_id",
            table: "product_sub_recipe_usages",
            column: "product_id",
            principalTable: "products",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_product_sub_recipe_usages_sub_recipes_sub_recipe_id",
            table: "product_sub_recipe_usages",
            column: "sub_recipe_id",
            principalTable: "sub_recipes",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_raw_materials_sub_recipes_sub_recipe_id",
            table: "raw_materials",
            column: "sub_recipe_id",
            principalTable: "sub_recipes",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_recipe_lines_raw_materials_ingredient_id",
            table: "sub_recipe_lines",
            column: "ingredient_id",
            principalTable: "raw_materials",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_recipe_lines_sub_recipes_sub_recipe_id",
            table: "sub_recipe_lines",
            column: "sub_recipe_id",
            principalTable: "sub_recipes",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_recipe_packaging_lines_raw_materials_packaging_material",
            table: "sub_recipe_packaging_lines",
            column: "packaging_material_id",
            principalTable: "raw_materials",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_recipe_packaging_lines_sub_recipes_sub_recipe_id",
            table: "sub_recipe_packaging_lines",
            column: "sub_recipe_id",
            principalTable: "sub_recipes",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_recipe_packaging_lines_units_of_measure_unit_of_measure",
            table: "sub_recipe_packaging_lines",
            column: "unit_of_measure_id",
            principalTable: "units_of_measure",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_recipes_products_owner_product_id",
            table: "sub_recipes",
            column: "owner_product_id",
            principalTable: "products",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_recipes_sub_recipe_roles_role_id",
            table: "sub_recipes",
            column: "role_id",
            principalTable: "sub_recipe_roles",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_usage_add_in_lines_product_sub_recipe_usages_usage_id",
            table: "usage_add_in_lines",
            column: "usage_id",
            principalTable: "product_sub_recipe_usages",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_usage_section_lines_product_sub_recipe_usages_usage_id",
            table: "usage_section_lines",
            column: "usage_id",
            principalTable: "product_sub_recipe_usages",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_usage_section_lines_sub_recipes_section_sub_recipe_id",
            table: "usage_section_lines",
            column: "section_sub_recipe_id",
            principalTable: "sub_recipes",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_packaging_links_sub_recipes_linked_sub_recipe_id",
            table: "packaging_links");

        migrationBuilder.DropForeignKey(
            name: "fk_product_sub_recipe_usages_products_product_id",
            table: "product_sub_recipe_usages");

        migrationBuilder.DropForeignKey(
            name: "fk_product_sub_recipe_usages_sub_recipes_sub_recipe_id",
            table: "product_sub_recipe_usages");

        migrationBuilder.DropForeignKey(
            name: "fk_raw_materials_sub_recipes_sub_recipe_id",
            table: "raw_materials");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_recipe_lines_raw_materials_ingredient_id",
            table: "sub_recipe_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_recipe_lines_sub_recipes_sub_recipe_id",
            table: "sub_recipe_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_recipe_packaging_lines_raw_materials_packaging_material",
            table: "sub_recipe_packaging_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_recipe_packaging_lines_sub_recipes_sub_recipe_id",
            table: "sub_recipe_packaging_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_recipe_packaging_lines_units_of_measure_unit_of_measure",
            table: "sub_recipe_packaging_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_recipes_products_owner_product_id",
            table: "sub_recipes");

        migrationBuilder.DropForeignKey(
            name: "fk_sub_recipes_sub_recipe_roles_role_id",
            table: "sub_recipes");

        migrationBuilder.DropForeignKey(
            name: "fk_usage_add_in_lines_product_sub_recipe_usages_usage_id",
            table: "usage_add_in_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_usage_section_lines_product_sub_recipe_usages_usage_id",
            table: "usage_section_lines");

        migrationBuilder.DropForeignKey(
            name: "fk_usage_section_lines_sub_recipes_section_sub_recipe_id",
            table: "usage_section_lines");

        migrationBuilder.DropCheckConstraint(
            name: "CK_RawMaterials_SubRecipeMatchesSource",
            table: "raw_materials");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PackagingLinks_BulkLinksASet",
            table: "packaging_links");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PackagingLinks_OneTarget",
            table: "packaging_links");

        migrationBuilder.DropPrimaryKey(
            name: "pk_sub_recipes",
            table: "sub_recipes");

        migrationBuilder.DropPrimaryKey(
            name: "pk_sub_recipe_roles",
            table: "sub_recipe_roles");

        migrationBuilder.DropPrimaryKey(
            name: "pk_sub_recipe_packaging_lines",
            table: "sub_recipe_packaging_lines");

        migrationBuilder.DropCheckConstraint(
            name: "CK_SubRecipePackagingLines_QtyPerSet",
            table: "sub_recipe_packaging_lines");

        migrationBuilder.DropPrimaryKey(
            name: "pk_sub_recipe_lines",
            table: "sub_recipe_lines");

        migrationBuilder.DropCheckConstraint(
            name: "CK_SubRecipeLines_Grams",
            table: "sub_recipe_lines");

        migrationBuilder.DropPrimaryKey(
            name: "pk_product_sub_recipe_usages",
            table: "product_sub_recipe_usages");

        migrationBuilder.DropCheckConstraint(
            name: "CK_ProductSubRecipeUsages_AuthoredValue",
            table: "product_sub_recipe_usages");

        migrationBuilder.RenameTable(
            name: "sub_recipes",
            newName: "sub_assemblies");

        migrationBuilder.RenameTable(
            name: "sub_recipe_roles",
            newName: "sub_assembly_roles");

        migrationBuilder.RenameTable(
            name: "sub_recipe_packaging_lines",
            newName: "sub_assembly_packaging_lines");

        migrationBuilder.RenameTable(
            name: "sub_recipe_lines",
            newName: "sub_assembly_lines");

        migrationBuilder.RenameTable(
            name: "product_sub_recipe_usages",
            newName: "product_sub_assembly_usages");

        migrationBuilder.RenameColumn(
            name: "section_sub_recipe_id",
            table: "usage_section_lines",
            newName: "section_sub_assembly_id");

        migrationBuilder.RenameIndex(
            name: "ix_usage_section_lines_usage_id_section_sub_recipe_id",
            table: "usage_section_lines",
            newName: "ix_usage_section_lines_usage_id_section_sub_assembly_id");

        migrationBuilder.RenameIndex(
            name: "ix_usage_section_lines_section_sub_recipe_id",
            table: "usage_section_lines",
            newName: "ix_usage_section_lines_section_sub_assembly_id");

        migrationBuilder.RenameColumn(
            name: "sub_recipe_id",
            table: "raw_materials",
            newName: "sub_assembly_id");

        migrationBuilder.RenameIndex(
            name: "ix_raw_materials_sub_recipe_id",
            table: "raw_materials",
            newName: "ix_raw_materials_sub_assembly_id");

        migrationBuilder.RenameColumn(
            name: "linked_sub_recipe_id",
            table: "packaging_links",
            newName: "linked_sub_assembly_id");

        migrationBuilder.RenameIndex(
            name: "ix_packaging_links_linked_sub_recipe_id",
            table: "packaging_links",
            newName: "ix_packaging_links_linked_sub_assembly_id");

        migrationBuilder.RenameIndex(
            name: "ix_sub_recipes_role_id",
            table: "sub_assemblies",
            newName: "ix_sub_assemblies_role_id");

        migrationBuilder.RenameIndex(
            name: "ix_sub_recipes_owner_product_id",
            table: "sub_assemblies",
            newName: "ix_sub_assemblies_owner_product_id");

        migrationBuilder.RenameIndex(
            name: "ix_sub_recipes_name",
            table: "sub_assemblies",
            newName: "ix_sub_assemblies_name");

        migrationBuilder.RenameIndex(
            name: "ix_sub_recipe_roles_name",
            table: "sub_assembly_roles",
            newName: "ix_sub_assembly_roles_name");

        migrationBuilder.RenameColumn(
            name: "sub_recipe_id",
            table: "sub_assembly_packaging_lines",
            newName: "sub_assembly_id");

        migrationBuilder.RenameIndex(
            name: "ix_sub_recipe_packaging_lines_unit_of_measure_id",
            table: "sub_assembly_packaging_lines",
            newName: "ix_sub_assembly_packaging_lines_unit_of_measure_id");

        migrationBuilder.RenameIndex(
            name: "ix_sub_recipe_packaging_lines_sub_recipe_id_packaging_material",
            table: "sub_assembly_packaging_lines",
            newName: "ix_sub_assembly_packaging_lines_sub_assembly_id_packaging_mate");

        migrationBuilder.RenameIndex(
            name: "ix_sub_recipe_packaging_lines_packaging_material_id",
            table: "sub_assembly_packaging_lines",
            newName: "ix_sub_assembly_packaging_lines_packaging_material_id");

        migrationBuilder.RenameColumn(
            name: "sub_recipe_id",
            table: "sub_assembly_lines",
            newName: "sub_assembly_id");

        migrationBuilder.RenameIndex(
            name: "ix_sub_recipe_lines_sub_recipe_id_ingredient_id",
            table: "sub_assembly_lines",
            newName: "ix_sub_assembly_lines_sub_assembly_id_ingredient_id");

        migrationBuilder.RenameIndex(
            name: "ix_sub_recipe_lines_ingredient_id",
            table: "sub_assembly_lines",
            newName: "ix_sub_assembly_lines_ingredient_id");

        migrationBuilder.RenameColumn(
            name: "sub_recipe_id",
            table: "product_sub_assembly_usages",
            newName: "sub_assembly_id");

        migrationBuilder.RenameIndex(
            name: "ix_product_sub_recipe_usages_sub_recipe_id",
            table: "product_sub_assembly_usages",
            newName: "ix_product_sub_assembly_usages_sub_assembly_id");

        migrationBuilder.RenameIndex(
            name: "ix_product_sub_recipe_usages_product_id_sub_recipe_id",
            table: "product_sub_assembly_usages",
            newName: "ix_product_sub_assembly_usages_product_id_sub_assembly_id");

        migrationBuilder.AddPrimaryKey(
            name: "pk_sub_assemblies",
            table: "sub_assemblies",
            column: "id");

        migrationBuilder.AddPrimaryKey(
            name: "pk_sub_assembly_roles",
            table: "sub_assembly_roles",
            column: "id");

        migrationBuilder.AddPrimaryKey(
            name: "pk_sub_assembly_packaging_lines",
            table: "sub_assembly_packaging_lines",
            column: "id");

        migrationBuilder.AddPrimaryKey(
            name: "pk_sub_assembly_lines",
            table: "sub_assembly_lines",
            column: "id");

        migrationBuilder.AddPrimaryKey(
            name: "pk_product_sub_assembly_usages",
            table: "product_sub_assembly_usages",
            column: "id");

        migrationBuilder.AddCheckConstraint(
            name: "CK_RawMaterials_SubAssemblyMatchesSource",
            table: "raw_materials",
            sql: "(source = 'Made') = (sub_assembly_id IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PackagingLinks_BulkLinksASet",
            table: "packaging_links",
            sql: "NOT is_bulk OR linked_sub_assembly_id IS NOT NULL");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PackagingLinks_OneTarget",
            table: "packaging_links",
            sql: "(linked_product_id IS NOT NULL AND linked_sub_assembly_id IS NULL) OR (linked_product_id IS NULL AND linked_sub_assembly_id IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_SubAssemblyPackagingLines_QtyPerSet",
            table: "sub_assembly_packaging_lines",
            sql: "qty_per_set > 0");

        migrationBuilder.AddCheckConstraint(
            name: "CK_SubAssemblyLines_Grams",
            table: "sub_assembly_lines",
            sql: "grams > 0");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ProductSubAssemblyUsages_AuthoredValue",
            table: "product_sub_assembly_usages",
            sql: "authored_value >= 0");

        migrationBuilder.AddForeignKey(
            name: "fk_packaging_links_sub_assemblies_linked_sub_assembly_id",
            table: "packaging_links",
            column: "linked_sub_assembly_id",
            principalTable: "sub_assemblies",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_product_sub_assembly_usages_products_product_id",
            table: "product_sub_assembly_usages",
            column: "product_id",
            principalTable: "products",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_product_sub_assembly_usages_sub_assemblies_sub_assembly_id",
            table: "product_sub_assembly_usages",
            column: "sub_assembly_id",
            principalTable: "sub_assemblies",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_raw_materials_sub_assemblies_sub_assembly_id",
            table: "raw_materials",
            column: "sub_assembly_id",
            principalTable: "sub_assemblies",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_assemblies_products_owner_product_id",
            table: "sub_assemblies",
            column: "owner_product_id",
            principalTable: "products",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_assemblies_sub_assembly_roles_role_id",
            table: "sub_assemblies",
            column: "role_id",
            principalTable: "sub_assembly_roles",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_assembly_lines_raw_materials_ingredient_id",
            table: "sub_assembly_lines",
            column: "ingredient_id",
            principalTable: "raw_materials",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_assembly_lines_sub_assemblies_sub_assembly_id",
            table: "sub_assembly_lines",
            column: "sub_assembly_id",
            principalTable: "sub_assemblies",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_assembly_packaging_lines_raw_materials_packaging_materi",
            table: "sub_assembly_packaging_lines",
            column: "packaging_material_id",
            principalTable: "raw_materials",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_assembly_packaging_lines_sub_assemblies_sub_assembly_id",
            table: "sub_assembly_packaging_lines",
            column: "sub_assembly_id",
            principalTable: "sub_assemblies",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_sub_assembly_packaging_lines_units_of_measure_unit_of_measu",
            table: "sub_assembly_packaging_lines",
            column: "unit_of_measure_id",
            principalTable: "units_of_measure",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_usage_add_in_lines_product_sub_assembly_usages_usage_id",
            table: "usage_add_in_lines",
            column: "usage_id",
            principalTable: "product_sub_assembly_usages",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_usage_section_lines_product_sub_assembly_usages_usage_id",
            table: "usage_section_lines",
            column: "usage_id",
            principalTable: "product_sub_assembly_usages",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_usage_section_lines_sub_assemblies_section_sub_assembly_id",
            table: "usage_section_lines",
            column: "section_sub_assembly_id",
            principalTable: "sub_assemblies",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }
}
