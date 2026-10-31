using System.Windows;
using TinapayanPreweigh.UI.ViewModels;

namespace TinapayanPreweigh.UI;

/// <summary>
/// Wires a ViewModelBase's ConfirmDelete interaction to a native MessageBox, one call per View's constructor, as in
/// TinapayanRMS. Kept in the View layer, since showing a MessageBox is what a View does to answer the interaction; a test
/// registers a handler of its own that answers at once.
/// </summary>
public static class ConfirmDeleteHandlerRegistration
{
    /// <returns>The registration. A screen that lives as long as the app can ignore it.</returns>
    public static IDisposable RegisterNativeMessageBoxHandler(this ViewModelBase viewModel) =>
        viewModel.ConfirmDelete.RegisterHandler(interaction =>
        {
            // "Confirm" rather than "Confirm Delete": the same interaction asks about anything that can't be undone, and
            // the message itself says which.
            var result = MessageBox.Show(interaction.Input, "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            interaction.SetOutput(result == MessageBoxResult.Yes);
        });
}
