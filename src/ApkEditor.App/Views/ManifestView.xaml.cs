using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ApkEditor.App.ViewModels;

namespace ApkEditor.App.Views;

public partial class ManifestView : UserControl
{
    public ManifestView()
    {
        InitializeComponent();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (DataContext is ManifestViewModel vm)
                vm.SelectedTab = "xml";
            _ = Dispatcher.InvokeAsync(() =>
            {
                XmlSearchBox.Focus();
                XmlSearchBox.SelectAll();
            }, DispatcherPriority.Loaded);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F3)
        {
            if (DataContext is ManifestViewModel vm)
                vm.SelectedTab = "xml";
            if (Keyboard.Modifiers == ModifierKeys.Shift) XmlEditor.FindPrevious();
            else XmlEditor.FindNext();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && DataContext is ManifestViewModel manifest
            && !string.IsNullOrEmpty(manifest.XmlSearchQuery)
            && (XmlSearchBox.IsKeyboardFocusWithin || XmlEditor.IsKeyboardFocusWithin))
        {
            manifest.XmlSearchQuery = "";
            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }

    private void OnXmlSearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Enter and not Key.Return) return;
        if (Keyboard.Modifiers == ModifierKeys.Shift) XmlEditor.FindPrevious();
        else XmlEditor.FindNext();
        e.Handled = true;
    }

    private void OnXmlFindNext(object sender, System.Windows.RoutedEventArgs e) => XmlEditor.FindNext();

    private void OnXmlFindPrev(object sender, System.Windows.RoutedEventArgs e) => XmlEditor.FindPrevious();
}
