using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace ODEliteTracker.Helpers
{
    /// <summary>For what behaves differently on Linux, under Wine or Proton.</summary>
    public static class WineSupport
    {
        public static bool IsWine { get; } = NativeLibrary.TryLoad("ntdll.dll", out var ntdll) && NativeLibrary.TryGetExport(ntdll, "wine_get_version", out _);

        public static void Initialise()
        {
            if (IsWine)
                SelectRowsWithoutFocus();
        }

        /// <summary>WPF only selects a clicked row if that row can also take the keyboard focus, which can fail under Wine.</summary>
        private static void SelectRowsWithoutFocus()
        {
            EventManager.RegisterClassHandler(typeof(ListBoxItem), UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler(OnRowClicked));
        }

        private static void OnRowClicked(object sender, MouseButtonEventArgs e)
        {
            // Rows added or taken away with a key held are left to WPF
            if (e.Handled || Keyboard.Modifiers != ModifierKeys.None
                || sender is not ListBoxItem { IsSelected: false, IsEnabled: true } row
                || ItemsControl.ItemsControlFromItemContainer(row) is not ListBox { SelectionMode: not SelectionMode.Multiple } list)
                return;

            if (list.SelectionMode == SelectionMode.Extended)
                list.UnselectAll();
            row.SetCurrentValue(Selector.IsSelectedProperty, true);
        }
    }
}
