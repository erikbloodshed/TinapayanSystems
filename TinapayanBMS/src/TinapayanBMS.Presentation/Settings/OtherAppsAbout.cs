using Tinapayan.Shared.Core.Interfaces;
using TinapayanBMS.ApplicationCore.Mms;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Sms;

namespace TinapayanBMS.Presentation.Settings;

/// <summary>About's card on the business's other apps this one asks: where this PC reaches each. Their keys aren't told.</summary>
public sealed class OtherAppsAbout(IViewStateStore viewState) : IAboutPart
{
    private const string NotConnected = "Not connected";

    public string Title => "Connected To";

    public IReadOnlyList<AboutFact> Known =>
    [
        new("Recipe API", RmsSettings.ReadFrom(viewState).Address),
        new("Sales Order API", SmsSettings.ReadFrom(viewState).Address ?? NotConnected),
        new("MMS Server", MmsSettings.ReadFrom(viewState).Address ?? NotConnected),
    ];
}
