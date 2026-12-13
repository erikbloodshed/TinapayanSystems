using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Presentation.Trees;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Shared;

/// <summary>A record view, whose list's renames and moves are checked by <see cref="SavedVersionCheck"/>.</summary>
public abstract class RecordViewState<TForm>(ILogger logger) : RecordViewState<TForm, SavedVersionCheck>(logger), IRecordListHost
    where TForm : ScreenState, ITabForm, IDisposable;
