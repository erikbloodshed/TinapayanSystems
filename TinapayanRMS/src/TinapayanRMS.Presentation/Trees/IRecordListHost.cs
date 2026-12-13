using Tinapayan.Shared.Presentation.Trees;
using TinapayanRMS.ApplicationCore.Rules;

namespace TinapayanRMS.Presentation.Trees;

/// <summary>What a record screen's list asks of the screen, its writes checked by <see cref="SavedVersionCheck"/>; each list's own interface adds to it.</summary>
public interface IRecordListHost : IRecordListHost<SavedVersionCheck>;
