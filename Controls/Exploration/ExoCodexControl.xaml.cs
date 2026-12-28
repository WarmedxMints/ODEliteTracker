using ODEliteTracker.ViewModels.ModelViews.Exploration;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Interaction logic for ExoCodexControl.xaml
    /// </summary>
    public partial class ExoCodexControl : UserControl
    {
        private ExoCodexVM? codex;

        public ExoCodexControl()
        {
            InitializeComponent();
            Loaded += (_, _) => Watch(DataContext as ExoCodexVM);
            Unloaded += (_, _) => Watch(null);
            // Being loaded isn't enough, as that includes tabs which haven't been opened
            IsVisibleChanged += (_, _) => codex?.Finds.SetShown(IsVisible);
            DataContextChanged += (_, e) =>
            {
                if (IsLoaded)
                    Watch(e.NewValue as ExoCodexVM);
            };
        }

        private void Watch(ExoCodexVM? value)
        {
            if (codex is not null)
            {
                codex.PropertyChanged -= Codex_PropertyChanged;
                codex.Finds.SetShown(false);
            }
            codex = value;
            if (codex is null)
                return;
            codex.PropertyChanged += Codex_PropertyChanged;
            codex.Finds.SetShown(IsVisible);
            ShowSelected();
        }

        private void Codex_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(ExoCodexVM.Selected))
                return;
            PageScroll.ScrollToTop();
            ShowSelected();
        }

        // After the list has been laid out, as it may only just have been shown
        private void ShowSelected() => Dispatcher.InvokeAsync(() =>
        {
            if (codex?.Selected is { } selected)
                SpeciesList.ScrollIntoView(selected);
        }, DispatcherPriority.Loaded);

        private void Bioforge_Click(object sender, RoutedEventArgs e)
        {
            if (codex?.Page is not { } page)
                return;

            if (page.Variants.Count < 2)
            {
                codex.OpenBioforgeCommand.Execute(page.HasVariants ? page.Variants[0].FullName : page.Name);
                return;
            }

            var menu = CreateBioforgeMenu(codex, page);
            menu.PlacementTarget = (Button)sender;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        // Bioforge has a page for each colour, and only shows them one after another when given a species
        private static ContextMenu CreateBioforgeMenu(ExoCodexVM codex, ExoCodexPage page)
        {
            var menu = new ContextMenu();

            foreach (var variant in page.Variants)
                menu.Items.Add(new MenuItem { Header = variant.Name, Command = codex.OpenBioforgeCommand, CommandParameter = variant.FullName });
            return menu;
        }

        // The back button on the side of a mouse returns to where the species was clicked
        protected override void OnPreviewMouseUp(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseUp(e);

            if (e.ChangedButton != MouseButton.XButton1 || BackButton.Command is not { } command || BackButton.IsVisible == false)
                return;

            command.Execute(null);
            e.Handled = true;
        }
    }
}
