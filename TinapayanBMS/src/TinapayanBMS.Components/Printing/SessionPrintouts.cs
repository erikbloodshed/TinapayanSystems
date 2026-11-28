using Microsoft.AspNetCore.Components;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Components.Printing;

/// <summary>What a recorded session prints: its weighing sheet, first, and its labels.</summary>
public static class SessionPrintouts
{
    public static IReadOnlyList<PrintChoice> For(PrepSession session) =>
    [
        new("Weighing Sheet", $"{session.SourceDescription} Weighing Sheet {session.PreparedAt:yyyy-MM-dd}", Draw<WeighingSheet>(session)),
        new("Labels", $"{session.SourceDescription} Labels {session.PreparedAt:yyyy-MM-dd}", Draw<LabelSheet>(session)),
    ];

    private static RenderFragment Draw<TPrintout>(PrepSession session)
        where TPrintout : IComponent => builder =>
    {
        builder.OpenComponent<TPrintout>(0);
        builder.AddComponentParameter(1, nameof(WeighingSheet.Session), session);
        builder.CloseComponent();
    };
}
