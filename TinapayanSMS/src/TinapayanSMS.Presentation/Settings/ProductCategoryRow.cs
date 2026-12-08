using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.Presentation.Settings;

/// <summary>A row of Settings' Product Categories table: a category's name, and the code format its new products' codes follow.</summary>
public sealed class ProductCategoryRow : LookupTableRow<ProductCategory>
{
    private string _codeFormat = string.Empty;

    /// <summary>"BRD-####"; empty for none.</summary>
    public string CodeFormat
    {
        get => _codeFormat;
        set => RaiseAndSetIfChanged(ref _codeFormat, value ?? string.Empty);
    }

    public override bool IsBlank => string.IsNullOrWhiteSpace(Name) && string.IsNullOrWhiteSpace(CodeFormat);

    public override ProductCategory ToItem() =>
        new() { Id = Id, Name = Name.Trim(), CodeFormat = string.IsNullOrWhiteSpace(CodeFormat) ? null : CodeFormat.Trim() };

    protected override int IdOf(ProductCategory item) => item.Id;

    protected override void Show(ProductCategory stored)
    {
        Name = stored.Name;
        CodeFormat = stored.CodeFormat ?? string.Empty;
    }

    protected override bool DiffersFrom(ProductCategory stored) =>
        Name.Trim() != stored.Name || CodeFormat.Trim() != (stored.CodeFormat ?? string.Empty);
}
