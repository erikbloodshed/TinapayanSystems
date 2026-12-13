namespace Tinapayan.Shared.Presentation.Screens;

/// <summary>A record view as its page works it (RecordViewState): its tabs, its load, and the record its address names.</summary>
public interface IRecordView<TForm> : IRecordOpener
    where TForm : ScreenState, ITabForm, IDisposable
{
    RecordTabs<TForm> Tabs { get; }

    ScreenCommand LoadCommand { get; }

    /// <summary>An address is waiting for the view's load to open its record: what the view's address says meanwhile stays.</summary>
    bool IsOpeningRecord { get; }

    void ShowNumbered(int number);

    Task<bool> CloseTabAsync(RecordTab<TForm> tab);
}
