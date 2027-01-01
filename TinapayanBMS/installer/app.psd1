# What TinapayanBMS is, for the administrator's scripts the business's apps share (Shared\installer\scripts), which setup puts in
# Program Files\TinapayanBMS\Scripts with this file beside them. The same as its setup's TinapayanBMSApp.cs, which a test holds it to.
@{
    Name = 'TinapayanBMS'
    Role = 'tinapayanbms'

    # Its section of the database the business's apps share, and the database it had to itself before.
    Section = 'bms'
    EarlierDatabase = 'tinapayanbms'

    # The MSI's, which installed the versions before setup.
    MsiUpgradeCode = '{A1615E5E-2ADC-4177-9D93-53DB5DD4D464}'
}
