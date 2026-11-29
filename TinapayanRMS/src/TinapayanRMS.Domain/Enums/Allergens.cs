namespace TinapayanRMS.Domain.Enums;

/// <summary>
/// The allergens an ingredient carries, any number of them: the major food allergens a label declares. A made ingredient
/// marks its own (it doesn't add up its recipe's). TinapayanBMS reads them through the Recipe API to schedule an
/// allergen-free batch before one with an allergen and to print them on its Batch Sheets.
/// </summary>
[Flags]
public enum Allergens
{
    None = 0,
    Milk = 1,
    Egg = 2,
    Wheat = 4,
    Soy = 8,
    Peanut = 16,
    TreeNuts = 32,
    Fish = 64,
    Shellfish = 128,
    Sesame = 256,
}
