namespace TinapayanMMS.Presentation.Forms;

/// <summary>What a numbered form's status comes to, whatever its form's word for it: the colour of its badge (StatusBadge).</summary>
public enum FormTone
{
    /// <summary>Not acted on yet: a draft, or a form not saved yet.</summary>
    Draft,

    /// <summary>Under way: an open order, a sheet being counted.</summary>
    Open,

    /// <summary>Some of it done, or all of it with its last step to go: an order partly or all received.</summary>
    Partial,

    /// <summary>Finished: completed, posted, transferred, returned.</summary>
    Done,

    /// <summary>Called off: cancelled, declined.</summary>
    Cancelled,
}
