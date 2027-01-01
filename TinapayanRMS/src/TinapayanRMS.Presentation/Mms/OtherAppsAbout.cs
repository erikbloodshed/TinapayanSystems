using Tinapayan.Shared.Core.Interfaces;
using TinapayanRMS.ApplicationCore.Mms;

namespace TinapayanRMS.Presentation.Mms;

/// <summary>About's card on the business's other app this one asks: where this PC reaches MMS Server. Its key isn't told.</summary>
public sealed class OtherAppsAbout(IViewStateStore viewState) : IAboutPart
{
    public string Title => "Connected To";

    public IReadOnlyList<AboutFact> Known => [new("MMS Server", MmsSettings.ReadFrom(viewState).Address ?? "Not connected")];
}
