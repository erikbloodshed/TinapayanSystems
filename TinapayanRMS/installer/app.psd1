# What TinapayanRMS is, for the administrator's scripts the business's apps share (Shared\installer\scripts), which setup puts in
# Program Files\TinapayanRMS\Scripts with this file beside them. The same as its setup's TinapayanRMSApp.cs, which a test holds it to.
@{
    Name = 'TinapayanRMS'
    Role = 'tinapayanrms'

    # Its section of the database the business's apps share, and the database it had to itself before.
    Section = 'rms'
    EarlierDatabase = 'tinapayanrms'

    # The MSI's, which installed the versions before setup.
    MsiUpgradeCode = '{4E4A8926-1F88-40FF-A780-B8EC774B5CE3}'

    # What it runs as a Windows service on the PC that holds the database: its API, which the business's other apps read.
    Api = @{
        Title = 'Recipe API'
        Service = 'TinapayanRMSRecipeApi'
        Port = 5290
        TestPort = 5297
        Folder = 'RecipeApi'
        SettingsFile = 'recipeapi.json'
        VersionField = 'version'
        Reader = 'tinapayanrms_reader'
        Switch = 'recipe-api'
    }
}
