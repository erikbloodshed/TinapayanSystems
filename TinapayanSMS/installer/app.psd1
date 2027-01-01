# What TinapayanSMS is, for the administrator's scripts the business's apps share (Shared\installer\scripts), which setup puts in
# Program Files\TinapayanSMS\Scripts with this file beside them. The same as its setup's TinapayanSMSApp.cs, which a test holds it to.
@{
    Name = 'TinapayanSMS'
    Role = 'tinapayansms'

    # Its section of the database the business's apps share, and the database it had to itself before.
    Section = 'sms'
    EarlierDatabase = 'tinapayansms'

    # The MSI's, which installed the versions before setup.
    MsiUpgradeCode = '{F00AE85E-8060-4834-A07F-23268D9E17E4}'

    # What it runs as a Windows service on the PC that holds the database: its API, which the business's other apps read.
    Api = @{
        Title = 'Sales Order API'
        Service = 'TinapayanSMSSalesOrderApi'
        Port = 5291
        TestPort = 5298
        Folder = 'SalesOrderApi'
        SettingsFile = 'salesorderapi.json'
        VersionField = 'appVersion'
        Reader = 'tinapayansms_reader'
        Switch = 'sales-order-api'
    }
}
