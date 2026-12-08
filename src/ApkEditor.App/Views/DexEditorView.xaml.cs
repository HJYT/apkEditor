using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ApkEditor.App.ViewModels;
using ApkEditor.Core;

namespace ApkEditor.App.Views;

public partial class DexEditorView : UserControl
{
    public DexEditorView()
    {
        InitializeComponent();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    private void OnTreeSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is DexEditorViewModel vm && e.NewValue is ClassNode node)
            vm.OnTreeNodeSelected(node);
    }

    private async void OnHitDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is DexEditorViewModel vm && sender is ListBox list && list.SelectedItem is SearchHit hit)
        {
            if (vm.OpenHitCommand.CanExecute(hit))
                await vm.OpenHitCommand.ExecuteAsync(hit);
        }
    }
}
