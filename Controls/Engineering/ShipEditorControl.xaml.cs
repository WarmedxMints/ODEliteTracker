using ODEliteTracker.Localisation;
using ODEliteTracker.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace ODEliteTracker.Controls.Engineering
{
    public partial class ShipEditorControl : UserControl
    {
        //Runs while the mouse may open or close the rows for choosing a ship
        private readonly DispatcherTimer peekTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
        private bool isLeaving;
        private ContextMenu? shareMenu;

        public ShipEditorControl()
        {
            InitializeComponent();

            peekTimer.Tick += (_, _) => UpdatePeeking();
            LayoutUpdated += (_, _) => SetStatsHeight();
            Unloaded += (_, _) => StopPeeking();
            PreviewMouseDown += OnPreviewMouseDown;
        }

        private ShipEditorViewModel? ViewModel => DataContext as ShipEditorViewModel;

        //The modules get at least as much room as the stats. Warnings are left out, so that a new one doesn't move the modules
        private void SetStatsHeight()
        {
            const double margins = 60;

            FrameworkElement[] others = [Header, PipsRow, PowerRows, Credit];
            var used = others.Append(ShipControls).Where(x => x.Visibility == Visibility.Visible && (x != ShipControls || Grid.GetRow(x) == 1)).Sum(x => x.ActualHeight);
            var height = Math.Max(85, (ActualHeight - used - margins) / 2);

            if (Math.Abs(Stats.MaxHeight - height) > 1 || double.IsInfinity(Stats.MaxHeight))
                Stats.MaxHeight = height;
        }

        private void Share_Click(object sender, RoutedEventArgs e)
        {
            if (ViewModel is not { } viewModel)
                return;

            shareMenu = new() { PlacementTarget = (Button)sender, Placement = PlacementMode.Bottom };
            shareMenu.Items.Add(new MenuItem { Header = Loc.Get("Copy Share Code"), Command = viewModel.ShareCommand });
            shareMenu.Items.Add(new MenuItem { Header = Loc.Get("Copy Link"), Command = viewModel.CopyLinkCommand, ToolTip = Loc.Get("A short link. What you share is kept on our server") });
            shareMenu.Items.Add(new MenuItem { Header = Loc.Get("Open Link"), Command = viewModel.OpenLinkCommand });
            shareMenu.Items.Add(new MenuItem { Header = Loc.Get("Copy Long Link"), Command = viewModel.CopyLongLinkCommand, ToolTip = Loc.Get("Everything is in the link itself, so nothing is sent to our server") });
            shareMenu.IsOpen = true;
        }

        private void Header_MouseEnter(object sender, MouseEventArgs e)
        {
            if (ViewModel?.AutoHideShipControls == true)
                peekTimer.Start();
        }

        //Waits for a tick before opening or closing, so that passing over it does nothing
        private void UpdatePeeking()
        {
            if (ViewModel is not { AutoHideShipControls: true } viewModel)
            {
                peekTimer.Stop();
                return;
            }

            if (!viewModel.IsPeeking)
            {
                if (Header.IsMouseOver && !LinesPopup.IsOpen)
                    viewModel.IsPeeking = true;
                else if (!Header.IsMouseOver)
                    peekTimer.Stop();

                isLeaving = false;
                return;
            }

            var isInUse = Header.IsMouseOver || ShipControls.IsMouseOver || NameBox.IsKeyboardFocusWithin || IsListOpen;

            if (!isInUse && isLeaving)
                StopPeeking();

            isLeaving = !isInUse;
        }

        private bool IsListOpen => shareMenu?.IsOpen == true || OwnShipChoice.IsDropDownOpen || HullChoice.IsDropDownOpen || ShipChoice.IsDropDownOpen;

        private void StopPeeking()
        {
            peekTimer.Stop();
            isLeaving = false;

            if (ViewModel is not { IsPeeking: true } viewModel)
                return;

            //A name that is still being typed is kept
            if (NameBox.IsKeyboardFocusWithin)
                ShipsButton.Focus();

            viewModel.IsPeeking = false;
        }

        private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!Header.IsMouseOver && !ShipControls.IsMouseOver && !IsListOpen)
                StopPeeking();
        }

        private void ShipName_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
                return;

            //The name is saved when the box loses focus
            ShipChoice.Focus();
            e.Handled = true;
        }
    }
}
