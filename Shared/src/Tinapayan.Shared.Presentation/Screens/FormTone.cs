namespace Tinapayan.Shared.Presentation.Screens;

/// <summary>What an order's or another form's status comes to, whatever its form's word for it: the colour of its badge (StatusBadge).</summary>
public enum FormTone
{
    /// <summary>Not acted on yet: a draft, a form not saved yet, an order received and being checked.</summary>
    Draft,

    /// <summary>Under way: an open or accepted order, a sheet being counted.</summary>
    Open,

    /// <summary>Some of it done, or waiting on something before its next step: an order partly received, or awaiting an answer.</summary>
    Partial,

    /// <summary>Finished: completed, posted, transferred, returned, released.</summary>
    Done,

    /// <summary>Called off: cancelled, declined, replaced.</summary>
    Cancelled,
}
