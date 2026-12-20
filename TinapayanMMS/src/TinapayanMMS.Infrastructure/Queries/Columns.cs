using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure.Queries;

/// <summary>
/// Each entity's columns, id first, for the Dapper reads' SELECT lists (<see cref="Of{T}"/>): ColumnsTests checks them
/// against EF Core's model, so a column added to the model and not here fails. TinapayanRMS's.
/// </summary>
internal static class Columns
{
    internal static readonly IReadOnlyDictionary<Type, string[]> ByEntity = new Dictionary<Type, string[]>
    {
        [typeof(User)] = ["id", "user_name", "full_name", "password_hash", "password_salt", "password_iterations", "password_changed_at", "is_administrator", "is_active", "updated_at", "default_location_id"],
        [typeof(UserAccessRight)] = ["id", "user_id", "area", "can_view", "can_edit"],
        [typeof(UserSession)] = ["id", "token_hash", "user_id", "pc_name", "started_at", "last_seen_at", "ends_at", "ended_at"],
        [typeof(AppKey)] = ["id", "name", "key_hash", "opens", "user_id", "department_id", "created_at", "last_used_at"],
        [typeof(SecuritySettings)] = ["id", "session_hours", "auto_lock_minutes"],
        [typeof(UnitOfMeasure)] = ["id", "name", "abbreviation"],
        [typeof(ItemCategory)] = ["id", "name"],
        [typeof(Location)] = ["id", "name", "address", "is_active", "is_default"],
        [typeof(Sublocation)] = ["id", "location_id", "name"],
        [typeof(Department)] = ["id", "name", "is_active"],
        [typeof(StoresSettings)] = ["id", "receives_sublocation", "allows_negative_stock"],
        [typeof(TaxingScheme)] = ["id", "name", "tax_name", "rate", "is_active"],
        [typeof(PrintSettings)] = ["id", "paper_size", "orientation", "margins", "shop_name", "shop_address", "logo", "logo_content_type", "footer_note", "type_size"],
        [typeof(Item)] = ["id", "name", "description", "category_id", "standard_unit_id", "purchasing_unit_id", "purchasing_factor", "issuing_unit_id", "issuing_factor", "reorder_point", "reorder_quantity", "preferred_supplier_id", "last_supplier_id", "default_location_id", "default_sublocation", "remarks", "is_active", "rms_material_id", "updated_at", "inventory_type"],
        [typeof(ItemUnitChange)] = ["id", "item_id", "from_unit_id", "to_unit_id", "per_old", "changed_at", "changed_by_user_id"],
        [typeof(SupplierItem)] = ["id", "item_id", "supplier_id", "supplier_code", "pack_unit_id", "pack_factor", "last_price", "priced_on", "lead_time_days"],
        [typeof(StockLevel)] = ["id", "item_id", "location_id", "sublocation", "quantity"],
        [typeof(StockMovement)] = ["id", "occurred_at", "type", "item_id", "quantity", "from_location_id", "from_sublocation", "to_location_id", "to_sublocation", "department_id", "form_type", "form_id", "form_number", "user_id", "remarks"],
        [typeof(PurchaseOrder)] = ["id", "number", "status", "ordered_on", "supplier_id", "expected_on", "remarks", "created_by_user_id", "reason", "updated_at", "location_id", "supplier_reference", "tax_rate", "taxing_scheme_id", "tax_name"],
        [typeof(ReceivedLine)] = ["id", "purchase_order_id", "sort_order", "purchase_order_line_id", "item_id", "unit_id", "uom_factor", "quantity", "standard_quantity", "location_id", "sublocation", "unit_price", "received_on", "reference", "brings_stock"],
        [typeof(PurchaseOrderLine)] = ["id", "purchase_order_id", "sort_order", "item_id", "unit_id", "uom_factor", "quantity", "standard_quantity", "unit_price", "received_standard_quantity", "discount", "is_discount_percent", "returned_standard_quantity"],
        [typeof(Requisition)] = ["id", "number", "status", "requested_on", "needed_on", "department_id", "issue_from_location_id", "remarks", "created_by_user_id", "reason", "updated_at", "source_id", "slip_number"],
        [typeof(RequisitionLine)] = ["id", "requisition_id", "sort_order", "item_id", "unit_id", "uom_factor", "quantity", "standard_quantity", "released_standard_quantity"],
        [typeof(Release)] = ["id", "number", "requisition_id", "released_on", "department_id", "received_by", "remarks", "posted_by_user_id", "posted_at"],
        [typeof(ReleaseLine)] = ["id", "release_id", "sort_order", "requisition_line_id", "item_id", "location_id", "sublocation", "quantity", "brings_stock"],
        [typeof(StoresReturn)] = ["id", "number", "status", "returned_on", "department_id", "remarks", "created_by_user_id", "posted_by_user_id", "posted_at", "updated_at", "source_id"],
        [typeof(StoresReturnLine)] = ["id", "stores_return_id", "sort_order", "release_line_id", "item_id", "location_id", "sublocation", "quantity"],
        [typeof(MaterialTransfer)] = ["id", "number", "status", "transferred_on", "department_id", "location_id", "slip_number", "received_by", "remarks", "created_by_user_id", "updated_at"],
        [typeof(IssuedLine)] = ["id", "material_transfer_id", "sort_order", "item_id", "unit_id", "uom_factor", "quantity", "standard_quantity", "location_id", "sublocation", "brings_stock", "issued_on", "removed", "settled_item_id", "settled_standard_quantity", "settled_location_id", "settled_sublocation", "settled_brings_stock"],
        [typeof(StockReturn)] = ["id", "number", "direction", "status", "returned_on", "supplier_id", "department_id", "reference", "remarks", "created_by_user_id", "updated_at"],
        [typeof(StockReturnLine)] = ["id", "stock_return_id", "sort_order", "received_line_id", "issued_line_id", "item_id", "standard_quantity", "location_id", "sublocation", "brings_stock", "returned_on", "reason", "removed", "settled_item_id", "settled_standard_quantity", "settled_location_id", "settled_sublocation", "settled_brings_stock"],
        [typeof(StockAdjustment)] = ["id", "kind", "number", "status", "adjusted_on", "remarks", "reason", "created_by_user_id", "posted_by_user_id", "posted_at", "updated_at"],
        [typeof(StockAdjustmentLine)] = ["id", "stock_adjustment_id", "sort_order", "item_id", "location_id", "sublocation", "before", "change", "wastage_reason"],
        [typeof(CountSheet)] = ["id", "number", "status", "counted_on", "remarks", "created_by_user_id", "started_at", "completed_by_user_id", "completed_at", "updated_at"],
        [typeof(CountSheetLine)] = ["id", "count_sheet_id", "sort_order", "item_id", "location_id", "sublocation", "snapshot", "counted"],
        [typeof(StockTransfer)] = ["id", "number", "status", "transferred_on", "remarks", "created_by_user_id", "posted_by_user_id", "posted_at", "updated_at"],
        [typeof(StockTransferLine)] = ["id", "stock_transfer_id", "sort_order", "item_id", "from_location_id", "from_sublocation", "to_location_id", "to_sublocation", "quantity"],
        [typeof(Supplier)] = ["id", "name", "contact_person", "phone", "email", "address", "tin", "terms", "lead_time_days", "remarks", "is_active", "updated_at", "taxing_scheme_id"],
    };

    public static string Of<T>(string alias) => string.Join(", ", ByEntity[typeof(T)].Select(c => $"{alias}.{c}"));
}
