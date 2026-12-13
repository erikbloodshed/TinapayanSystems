using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.ApplicationCore.Rules;

namespace TinapayanBMS.Presentation.Trees;

/// <summary>What a record screen's list asks of the screen, its writes checked by <see cref="SavedVersionCheck"/>; each list's own interface adds to it.</summary>
public interface IRecordListHost : IRecordListHost<SavedVersionCheck>;
