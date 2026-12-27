using ODEliteTracker.ViewModels.ModelViews.Exploration;
using System.ComponentModel;
using System.Windows.Controls;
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
            DataContextChanged += (_, e) =>
            {
                if (IsLoaded)
                    Watch(e.NewValue as ExoCodexVM);
            };
        }

        private void Watch(ExoCodexVM? value)
        {
            if (codex is not null)
                codex.PropertyChanged -= Codex_PropertyChanged;
            codex = value;
            if (codex is null)
                return;
            codex.PropertyChanged += Codex_PropertyChanged;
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
