using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Queries;

/// <summary>
/// The columns every Dapper read selects for each entity, id first so a multi-mapped join can split on it. They're the
/// snake_case names EF gives the columns, which Dapper maps back to the PascalCase properties (DapperReads).
/// They must match EF's model exactly: a column left out here reads back as its default without any error.
/// ColumnsTests checks them against the model, so a new or renamed property fails that test until it's listed.
/// </summary>
internal static class Columns
{
    internal static readonly IReadOnlyDictionary<Type, string[]> ByEntity = new Dictionary<Type, string[]>
    {
        [typeof(UnitOfMeasure)] = ["id", "name", "abbreviation"],
        [typeof(RawMaterialCategory)] = ["id", "name", "type"],
        [typeof(RawMaterial)] =
        [
            "id", "name", "type", "category_id", "source", "weight_loss_percent", "linked_to_id", "weight_share_percent",
            "cost_share_percent", "base_unit_id", "cost_per_base_unit", "cost_buffer_percent", "buffered_cost_per_base_unit",
            "updated_at", "cost_updated_at", "sub_assembly_id", "target_cost_buffer_percent", "preferred_brand", "allergens", "tolerance_percent",
            "preferred_supplier", "preferred_supplier_id",
        ],
        [typeof(RawMaterialUnit)] = ["id", "raw_material_id", "unit_of_measure_id", "base_units_per_unit", "description"],
        [typeof(RawMaterialBrandPrice)] =
        [
            "id", "raw_material_id", "supplier", "brand", "pack_unit_id", "base_units_per_pack", "contents_quantity", "contents_unit_id",
            "price", "unit_id", "supplier_id",
        ],
        [typeof(RawMaterialPriceHistory)] =
        [
            "id", "raw_material_id", "date", "pack_unit_id", "base_units_per_pack", "contents_quantity", "contents_unit_id", "supplier",
            "brand", "price", "unit_id", "supplier_id",
        ],
        [typeof(IngredientAddInLine)] = ["id", "ingredient_id", "add_in_ingredient_id", "grams", "sort_order"],
        [typeof(SubAssemblyRole)] = ["id", "name", "sort_order", "is_packaging", "is_product_owned", "can_go_into_other_sections"],
        [typeof(SubAssembly)] = ["id", "name", "role_id", "owner_product_id", "section_name", "updated_at"],
        [typeof(SubAssemblyLine)] = ["id", "sub_assembly_id", "ingredient_id", "grams", "is_formula_base", "authored_bakers_percent", "sort_order"],
        [typeof(SubAssemblyPackagingLine)] = ["id", "sub_assembly_id", "packaging_material_id", "unit_id", "qty_per_set", "sort_order", "unit_of_measure_id"],
        [typeof(ProductCategory)] = ["id", "name", "wastage_percent", "labor_percent", "overhead_percent", "administrative_percent", "markup_percent", "markup_floor_percent"],
        [typeof(Product)] = ["id", "name", "description", "category_id", "quantity_required", "updated_at", "current_price", "stage", "is_composite", "includes_component_packaging", "deleted_at", "bulk_packaging_quantity", "folder_id"],
        [typeof(ProductFolder)] = ["id", "name", "stage", "parent_id"],
        [typeof(ProductComponent)] = ["id", "product_id", "component_product_id", "quantity", "sort_order"],
        [typeof(ProductTag)] = ["id", "name"],
        [typeof(Supplier)] = ["id", "name"],
        [typeof(ProductTagLink)] = ["id", "product_id", "tag_id"],
        [typeof(ProductSubAssemblyUsage)] = ["id", "product_id", "sub_assembly_id", "authored_field", "authored_value", "is_unlocked", "sort_order"],
        [typeof(UsageAddInLine)] = ["id", "usage_id", "ingredient_id", "grams", "sort_order"],
        [typeof(UsageSectionLine)] = ["id", "usage_id", "section_sub_assembly_id", "grams", "authored_bakers_percent", "position"],
        [typeof(PackagingLine)] =
            ["id", "product_id", "packaging_material_id", "unit_id", "qty_per_unit", "units_per_packaging_unit", "authored_field", "sort_order", "is_bulk", "unit_of_measure_id"],
        [typeof(CostingParameters)] =
            ["id", "product_id", "labor_percent", "overhead_percent", "administrative_percent", "margin_percent"],
        [typeof(CostingDefaults)] = ["id", "labor_percent", "overhead_percent", "administrative_percent", "margin_percent", "vat_percent", "wastage_percent", "new_product_stage", "cost_buffer_percent", "price_rounding_step", "markup_floor_percent", "show_allergens", "show_tolerance"],
        [typeof(AccessSettings)] = ["id", "password_hash", "password_salt", "password_iterations", "password_changed_at", "auto_lock_minutes"],
        [typeof(PrintSettings)] =
        [
            "id", "paper_size", "orientation", "margins", "shop_name", "shop_address", "logo", "logo_content_type", "footer_note",
            "type_size", "omit_unit_costs", "omit_percentages", "omit_figures", "omit_price_comparison",
        ],
        [typeof(PackagingLink)] = ["id", "product_id", "linked_product_id", "linked_sub_assembly_id", "is_bulk"],
        [typeof(ProductVersion)] = ["id", "product_id", "number", "saved_at", "note", "content"],
        [typeof(PriceScenario)] = ["id", "name", "saved_at"],
        [typeof(PriceScenarioLine)] = ["id", "price_scenario_id", "raw_material_id", "change_percent", "new_price", "sort_order"],
        [typeof(Upgrades.DataUpgrade)] = ["id", "applied_at"],
    };

    /// <summary>
    /// The columns kept under a name their property no longer has, read as the property's (Dapper maps by name): the markup
    /// on cost, stored as margin_percent, its name before 2026-11-22, which the Recipe API reads too
    /// (CostingParametersConfiguration); and the suppliers as typed before they were a list (2026-12-03), kept under their
    /// old names until a later migration drops them. A packaging line's legacy unit_id (2026-12-04) is listed but read into
    /// nothing (its property is LegacyUnitId, which only PackagingLineUnitsUpgrade reads, through EF).
    /// </summary>
    private static readonly Dictionary<string, string> ReadAs = new()
    {
        ["margin_percent"] = "markup_percent",
        ["supplier"] = "legacy_supplier",
        ["preferred_supplier"] = "legacy_preferred_supplier",
    };

    /// <summary><typeparamref name="T"/>'s columns qualified by <paramref name="alias"/>, for a SELECT list.</summary>
    public static string Of<T>(string alias) =>
        string.Join(", ", ByEntity[typeof(T)].Select(c => ReadAs.TryGetValue(c, out var property) ? $"{alias}.{c} AS {property}" : $"{alias}.{c}"));
}
