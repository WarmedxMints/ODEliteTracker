using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace ODEliteTracker.Controls
{
    /// <summary>
    /// Rearranges a view's panels when the window is portrait, such as on a monitor turned on its side.
    /// The views are laid out for a wide window, so panels that sit side by side are put one above the other instead.
    /// Nothing is changed in a landscape window.
    /// </summary>
    /// <remarks>
    /// <para>Host goes on whatever holds the views. It sets IsOn, which everything inside inherits.</para>
    /// <para>Rows and Columns go on a grid, and are the ones to use while portrait. With only one of them given, the grid keeps
    /// its own for the other and every child spans all of them, which leaves any sizes bound to the settings alone.</para>
    /// <para>At goes on the grid's children, as "row, column, column span, row span". Only the row is needed.</para>
    /// <para>Fill goes on one of the grid's children, to give it all of the space and hide the others. It works in any window.</para>
    /// <para>Key remembers where the splitters were dragged to.</para>
    /// </remarks>
    public static class Stacked
    {
        /// <summary>Views fit side by side from here, even in a portrait window</summary>
        private const double WideEnough = 1500;
        /// <summary>How much taller than wide it has to be, so that a nearly square window is left alone</summary>
        private const double PortraitRatio = 1.2;
        private const double SplitterSize = 4;
        private const double MinPanelSize = 60;

        /// <summary>Where the splitters were left, by key. Belongs to the settings</summary>
        public static Dictionary<string, List<GridLength>> Sizes { get; set; } = [];

        #region Attached properties
        public static readonly DependencyProperty HostProperty =
            DependencyProperty.RegisterAttached("Host", typeof(bool), typeof(Stacked), new PropertyMetadata(false, OnHostChanged));
        public static bool GetHost(DependencyObject obj) => (bool)obj.GetValue(HostProperty);
        public static void SetHost(DependencyObject obj, bool value) => obj.SetValue(HostProperty, value);

        public static readonly DependencyProperty IsOnProperty =
            DependencyProperty.RegisterAttached("IsOn", typeof(bool), typeof(Stacked),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits, OnIsOnChanged));
        public static bool GetIsOn(DependencyObject obj) => (bool)obj.GetValue(IsOnProperty);
        public static void SetIsOn(DependencyObject obj, bool value) => obj.SetValue(IsOnProperty, value);

        public static readonly DependencyProperty RowsProperty =
            DependencyProperty.RegisterAttached("Rows", typeof(string), typeof(Stacked), new PropertyMetadata(null, OnLayoutChanged));
        public static string? GetRows(DependencyObject obj) => (string?)obj.GetValue(RowsProperty);
        public static void SetRows(DependencyObject obj, string? value) => obj.SetValue(RowsProperty, value);

        public static readonly DependencyProperty ColumnsProperty =
            DependencyProperty.RegisterAttached("Columns", typeof(string), typeof(Stacked), new PropertyMetadata(null, OnLayoutChanged));
        public static string? GetColumns(DependencyObject obj) => (string?)obj.GetValue(ColumnsProperty);
        public static void SetColumns(DependencyObject obj, string? value) => obj.SetValue(ColumnsProperty, value);

        public static readonly DependencyProperty AtProperty =
            DependencyProperty.RegisterAttached("At", typeof(string), typeof(Stacked), new PropertyMetadata(null));
        public static string? GetAt(DependencyObject obj) => (string?)obj.GetValue(AtProperty);
        public static void SetAt(DependencyObject obj, string? value) => obj.SetValue(AtProperty, value);

        public static readonly DependencyProperty KeyProperty =
            DependencyProperty.RegisterAttached("Key", typeof(string), typeof(Stacked), new PropertyMetadata(null));
        public static string? GetKey(DependencyObject obj) => (string?)obj.GetValue(KeyProperty);
        public static void SetKey(DependencyObject obj, string? value) => obj.SetValue(KeyProperty, value);

        public static readonly DependencyProperty FillProperty =
            DependencyProperty.RegisterAttached("Fill", typeof(bool), typeof(Stacked), new PropertyMetadata(false, OnFillChanged));
        public static bool GetFill(DependencyObject obj) => (bool)obj.GetValue(FillProperty);
        public static void SetFill(DependencyObject obj, bool value) => obj.SetValue(FillProperty, value);

        /// <summary>What to put back when nothing fills the grid any more. Null while nothing does</summary>
        private static readonly DependencyProperty BeforeFillProperty =
            DependencyProperty.RegisterAttached("BeforeFill", typeof(Before), typeof(Stacked), new PropertyMetadata(null));

        /// <summary>What to put back when the window is landscape again. Null while it is</summary>
        private static readonly DependencyProperty BeforeProperty =
            DependencyProperty.RegisterAttached("Before", typeof(Before), typeof(Stacked), new PropertyMetadata(null));
        #endregion

        private sealed class Before
        {
            public List<RowDefinition>? Rows { get; set; }
            public List<ColumnDefinition>? Columns { get; set; }
            public List<(DependencyObject Element, DependencyProperty Property, object Value)> Values { get; } = [];

            /// <summary>Sets a value, keeping what was there. A value from a style is cleared back to rather than copied</summary>
            public void Set(DependencyObject element, DependencyProperty property, object value)
            {
                Values.Add((element, property, element.ReadLocalValue(property)));
                element.SetValue(property, value);
            }
        }

        private static void OnHostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not FrameworkElement element)
                return;

            element.SizeChanged -= Host_SizeChanged;
            if (e.NewValue is true)
                element.SizeChanged += Host_SizeChanged;
        }

        private static void Host_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            var portrait = e.NewSize.Width < WideEnough && e.NewSize.Height > e.NewSize.Width * PortraitRatio;
            SetIsOn((DependencyObject)sender, portrait);
        }

        private static void OnLayoutChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Grid grid)
                return;

            // The children aren't there yet
            grid.Loaded -= Grid_Loaded;
            grid.Loaded += Grid_Loaded;
            grid.RemoveHandler(Thumb.DragCompletedEvent, (DragCompletedEventHandler)Grid_DragCompleted);
            grid.AddHandler(Thumb.DragCompletedEvent, (DragCompletedEventHandler)Grid_DragCompleted);
        }

        private static void Grid_Loaded(object sender, RoutedEventArgs e) => Update((Grid)sender);

        private static void OnIsOnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is Grid { IsLoaded: true } grid && (GetRows(grid) is not null || GetColumns(grid) is not null))
                Update(grid);
        }

        private static void OnFillChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not FrameworkElement { Parent: Grid { IsLoaded: true } grid })
                return;

            // This also changes as the view is taken away, when the grid can't be changed
            grid.Dispatcher.InvokeAsync(() =>
            {
                if (grid.IsLoaded)
                    Update(grid);
            }, DispatcherPriority.Loaded);
        }

        private static void Update(Grid grid)
        {
            // Filling goes on top of the layout for the window, so it comes off first and goes back last
            if (grid.GetValue(BeforeFillProperty) is Before beforeFill)
            {
                PutBack(grid, beforeFill);
                grid.ClearValue(BeforeFillProperty);
            }

            var before = (Before?)grid.GetValue(BeforeProperty);

            if (GetIsOn(grid) != before is not null)
            {
                if (before is null)
                    Stack(grid);
                else
                    Unstack(grid, before);
            }

            if (grid.Children.OfType<UIElement>().FirstOrDefault(GetFill) is { } child)
                Fill(grid, child);
        }

        private static void Fill(Grid grid, UIElement child)
        {
            var before = new Before { Rows = [.. grid.RowDefinitions], Columns = [.. grid.ColumnDefinitions] };

            grid.RowDefinitions.Clear();
            grid.ColumnDefinitions.Clear();

            foreach (UIElement other in grid.Children)
            {
                if (other != child)
                    before.Set(other, UIElement.VisibilityProperty, Visibility.Collapsed);
            }

            grid.SetValue(BeforeFillProperty, before);
        }

        private static void Stack(Grid grid)
        {
            var rows = Parse(GetRows(grid));
            var columns = Parse(GetColumns(grid));
            var before = new Before();

            if (GetKey(grid) is string key && Sizes.TryGetValue(key, out var saved))
            {
                // Saved by a version that had a different number of panels
                if (saved.Count == rows?.Count)
                    rows = saved;
                else
                    Sizes.Remove(key);
            }

            var ownRows = Math.Max(1, grid.RowDefinitions.Count);
            var ownColumns = Math.Max(1, grid.ColumnDefinitions.Count);

            if (rows is not null)
            {
                before.Rows = [.. grid.RowDefinitions];
                grid.RowDefinitions.Clear();
                foreach (var row in rows)
                    grid.RowDefinitions.Add(new() { Height = row, MinHeight = row.IsStar ? MinPanelSize : 0 });
            }

            if (columns is not null)
            {
                before.Columns = [.. grid.ColumnDefinitions];
                grid.ColumnDefinitions.Clear();
                foreach (var column in columns)
                    grid.ColumnDefinitions.Add(new() { Width = column });
            }
            else
            {
                // Everything spans them now, so together these could only make the panels wider than the window
                foreach (var column in grid.ColumnDefinitions)
                    before.Set(column, ColumnDefinition.MinWidthProperty, 0d);
            }

            foreach (UIElement child in grid.Children)
            {
                if (GetAt(child) is not string at)
                    continue;

                var place = at.Split(',').Select(int.Parse).ToArray();
                int Part(int index, int otherwise) => place.Length > index ? place[index] : otherwise;

                before.Set(child, Grid.RowProperty, rows is null ? 0 : place[0]);
                before.Set(child, Grid.RowSpanProperty, rows is null ? ownRows : Part(3, 1));
                before.Set(child, Grid.ColumnProperty, columns is null ? 0 : Part(1, 0));
                before.Set(child, Grid.ColumnSpanProperty, columns is null ? ownColumns : Part(2, 1));

                if (child is GridSplitter splitter)
                    Turn(splitter, before, rows is not null);
            }

            grid.SetValue(BeforeProperty, before);
        }

        private static void Turn(GridSplitter splitter, Before before, bool toHorizontal)
        {
            before.Set(splitter, GridSplitter.ResizeDirectionProperty, toHorizontal ? GridResizeDirection.Rows : GridResizeDirection.Columns);
            before.Set(splitter, GridSplitter.ResizeBehaviorProperty, GridResizeBehavior.PreviousAndNext);
            before.Set(splitter, FrameworkElement.WidthProperty, toHorizontal ? double.NaN : SplitterSize);
            before.Set(splitter, FrameworkElement.HeightProperty, toHorizontal ? SplitterSize : double.NaN);
            before.Set(splitter, FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            before.Set(splitter, FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Stretch);
            before.Set(splitter, FrameworkElement.MarginProperty, toHorizontal ? new Thickness(5, 0, 5, 0) : new Thickness(0, 5, 0, 5));
        }

        private static void Unstack(Grid grid, Before before)
        {
            PutBack(grid, before);
            grid.ClearValue(BeforeProperty);
        }

        private static void PutBack(Grid grid, Before before)
        {
            if (before.Rows is not null)
            {
                grid.RowDefinitions.Clear();
                before.Rows.ForEach(grid.RowDefinitions.Add);
            }

            if (before.Columns is not null)
            {
                grid.ColumnDefinitions.Clear();
                before.Columns.ForEach(grid.ColumnDefinitions.Add);
            }

            foreach (var (element, property, value) in before.Values)
            {
                if (value == DependencyProperty.UnsetValue)
                    element.ClearValue(property);
                else
                    element.SetValue(property, value);
            }
        }

        private static void Grid_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            // Scroll bars and splitters inside the panels come through here as well
            if (sender is Grid grid && e.OriginalSource is GridSplitter splitter && splitter.Parent == grid
                && GetKey(grid) is string key && grid.GetValue(BeforeProperty) is Before { Rows: not null })
            {
                Sizes[key] = [.. grid.RowDefinitions.Select(x => x.Height)];
            }
        }

        private static List<GridLength>? Parse(string? sizes)
        {
            if (string.IsNullOrWhiteSpace(sizes))
                return null;

            var converter = new GridLengthConverter();
            return [.. sizes.Split(',').Select(x => (GridLength)converter.ConvertFromInvariantString(x.Trim())!)];
        }
    }
}
