using Tinapayan.Shared.Setup;

namespace TinapayanRMS.Setup;

/// <summary>
/// TinapayanRMS as its setup installs it (docs/adr/0023, the repository's docs/adr/0003): everything TinapayanRMS-Setup.exe
/// knows of its app. The names are the business's installs' for good: a new one would leave the old behind on its PCs.
/// </summary>
public static class TinapayanRMSApp
{
    public static AppDescription Description { get; } = new()
    {
        Name = "TinapayanRMS",
        Accent = (32, 159, 181),
        About = "Recipes and costing for Tinapayan Festival Bakeshoppe.",
        Exe = "TinapayanRMS.Maui.exe",
        Role = "tinapayanrms",
        Database = "tinapayan",
        Section = "rms",
        EarlierDatabase = "tinapayanrms",
        Keeps = "recipes and prices",
        MsiUpgradeCode = "{4E4A8926-1F88-40FF-A780-B8EC774B5CE3}",
        EarlierPasswordPlaces = ["TinapayanRMS", "TinapayanMMS"],
        Service = new ApiDescription
        {
            Title = "Recipe API",
            Serves = "recipes, ingredients, prices and costs",
            ReadBy = "TinapayanBMS",
            ServiceName = "TinapayanRMSRecipeApi",
            Port = 5290,
            TestPort = 5297,
            Folder = "RecipeApi",
            Exe = "TinapayanRMS.RecipeApi.exe",
            SettingsFile = "recipeapi.json",
            SettingsSection = "RecipeApi",
            ReaderRole = "tinapayanrms_reader",
            Switch = "recipe-api",
        },
    };
}
