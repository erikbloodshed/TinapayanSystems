using System.Globalization;
using TinapayanBMS.ApplicationCore.Interfaces;

namespace TinapayanBMS.ApplicationCore.Sms;

/// <summary>
/// Where TinapayanSMS's Sales Order API is, and its key when it has one, kept in each Windows user's view state on each PC
/// as <see cref="Rms.RmsSettings"/> is. With no address, sales orders aren't taken from SMS at all: a shop without it
/// sees nothing of it.
/// </summary>
/// <param name="Address">Its base address, as http://sms-pc:5291; null when the link is off.</param>
public sealed record SmsSettings(string? Address, string? Key)
{
    /// <summary>The address on the SMS PC itself, as the Settings tab suggests it.</summary>
    public const string SuggestedAddress = "http://localhost:5291";

    /// <summary>Its key in the view state: a list of the address, then the key when there is one.</summary>
    public const string ViewStateKey = "sales-order-api";

    /// <summary>Where the last import got to on this PC: the NextSince SMS last gave, as ISO 8601.</summary>
    public const string SinceKey = "sales-order-api-since";

    /// <summary>The orders the Order Register refused on this PC, by number, which each import tries again.</summary>
    public const string RetryKey = "sales-order-api-retry";

    /// <summary>What the imports on this PC have already said needs a person, so each is said once: an order's number and change time.</summary>
    public const string ToldKey = "sales-order-api-told";

    public static SmsSettings Off { get; } = new(null, null);

    public bool IsOn => !string.IsNullOrWhiteSpace(Address);

    public static SmsSettings ReadFrom(IViewStateStore viewState) => viewState.ReadList(ViewStateKey) switch
    {
        [var address] => new(address, null),
        [var address, var key, ..] => new(address, key),
        _ => Off,
    };

    /// <summary>Keeps these in <paramref name="viewState"/>, in place of what it held; a new address starts the import over.</summary>
    public void WriteTo(IViewStateStore viewState)
    {
        if (!string.Equals(ReadFrom(viewState).Address, Address, StringComparison.OrdinalIgnoreCase))
        {
            viewState.WriteList(SinceKey, []);
            viewState.WriteList(RetryKey, []);
            viewState.WriteList(ToldKey, []);
        }

        viewState.WriteList(ViewStateKey, Address is null ? [] : Key is null ? [Address] : [Address, Key]);
    }

    public static DateTime? ReadSince(IViewStateStore viewState) =>
        viewState.ReadList(SinceKey) is [var text]
        && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var since)
            ? since
            : null;

    public static void WriteSince(IViewStateStore viewState, DateTime? since) =>
        viewState.WriteList(SinceKey, since is { } at ? [at.ToString("O", CultureInfo.InvariantCulture)] : []);}
