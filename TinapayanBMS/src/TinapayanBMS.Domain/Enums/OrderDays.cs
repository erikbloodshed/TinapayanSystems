namespace TinapayanBMS.Domain.Enums;

/// <summary>The days of the week a standing order is for, any number of them (Monday | Thursday).</summary>
[Flags]
public enum OrderDays
{
    None = 0,
    Sunday = 1 << 0,
    Monday = 1 << 1,
    Tuesday = 1 << 2,
    Wednesday = 1 << 3,
    Thursday = 1 << 4,
    Friday = 1 << 5,
    Saturday = 1 << 6,
    Weekdays = Monday | Tuesday | Wednesday | Thursday | Friday,
    EveryDay = Weekdays | Saturday | Sunday,
}
