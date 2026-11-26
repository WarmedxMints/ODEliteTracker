using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ODEliteTracker.Helpers
{
    public static class DataGridColumnHelper
    {
        //helpers:DataGridColumnHelper.AutoResizeTrigger="{Binding
        public static readonly DependencyProperty AutoResizeTriggerProperty =
            DependencyProperty.RegisterAttached(
                "AutoResizeTrigger",
                typeof(object),
                typeof(DataGridColumnHelper),
                new PropertyMetadata(null, OnAutoResizeTriggerChanged));

        public static object GetAutoResizeTrigger(DependencyObject obj) =>
            obj.GetValue(AutoResizeTriggerProperty);

        public static void SetAutoResizeTrigger(DependencyObject obj, object value) =>
            obj.SetValue(AutoResizeTriggerProperty, value);

        private static void OnAutoResizeTriggerChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is DataGridColumn column)
            {
                RecalculateColumnWidth(column);
            }
        }

        public static void RecalculateColumnWidth(DataGridColumn column)
        {
            // Step 1: Wait until data bindings and visual trees have updated
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                column.Width = new DataGridLength(0);

                // Step 2: Wait for the next render pass so WPF commits the 0 width before re-measuring Auto
                Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
                {
                    column.Width = DataGridLength.Auto;
                });
            });
        }
    }
}
