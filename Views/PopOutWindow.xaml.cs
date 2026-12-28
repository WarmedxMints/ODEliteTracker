using ODEliteTracker.Helpers;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.PopOuts;
using ODMVVM.Helpers;
using ODMVVM.Views;
using System.Timers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace ODEliteTracker.Views
{
    /// <summary>
    /// Interaction logic for PopOutWindow.xaml
    /// </summary>
    public partial class PopOutWindow : ODWindowBase
    {
        public PopOutWindow(PopOutViewModel model, SettingsStore settings)
        {
            this.settings = settings;
            DataContext = model;
            viewModel = model;
            checkForMouseTimer = new(250);
            checkForMouseTimer.Elapsed += OnMouseTimer;
            viewModel.CloseWindowEvent += ViewModel_CloseWindowEvent;
            Loaded += PopOutWindow_Loaded;
            Closing += PopOutWindow_Closing;
            SetAsToolWindow();
            InitializeComponent();
            ClickThroughButton.ToolTip = settings.OverlaySettings.GetClickThroughText();
        }

        private readonly SettingsStore settings;
        private bool _isTransparent;
        private bool _forceClosed;

        private void ViewModel_CloseWindowEvent(object? sender, EventArgs e)
        {
            checkForMouseTimer.Stop();
            checkForMouseTimer.Dispose();
            _forceClosed = true;
            Close();
        }

        private void PopOutWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_forceClosed == false)
            {
                checkForMouseTimer.Stop();
                checkForMouseTimer.Dispose();
                viewModel.OnWindowClosing();
            }
        }

        private async void PopOutWindow_Loaded(object sender, RoutedEventArgs e)
        {
            checkForMouseTimer.Start();
            await Task.Delay(100);
            SetRect();
        }

        //False once closed. The timer and anything after a delay can still run then
        private bool IsOnScreen => PresentationSource.FromVisual(this) != null;

        private Rect windowRect = new();
        private readonly System.Timers.Timer checkForMouseTimer;
        private readonly PopOutViewModel viewModel;
        private bool containsMouse;
        private void OnMouseTimer(object? sender, ElapsedEventArgs e)
        {
            if (_forceClosed)
                return;
            Application.Current?.Dispatcher.Invoke(() =>
            {
                if (!IsOnScreen)
                    return;

                if (viewModel.PauseWindowListener)
                {
                    viewModel.OnMouseEnter_Leave(true);
                    return;
                }
                //Get the mouse position
                var mousePos = ODMVVM.Helpers.ScreenHelper.GetMousePosition();
                SetRect();
                //Check if the mouse is within the window or one of its popups, which are separate windows
                containsMouse = windowRect.Contains(mousePos.X, mousePos.Y)
                                || GetPopupRect(ToolBarPopUp).Contains(mousePos.X, mousePos.Y)
                                || GetPopupRect(OpacityPopUp).Contains(mousePos.X, mousePos.Y)
                                || GetPopupRect(UiScalePopUp).Contains(mousePos.X, mousePos.Y);

                if (!containsMouse && HasLeftPopup(mousePos.X, mousePos.Y))
                {
                    //Losing the mouse closes the popup. The rest hides on the next check
                    Mouse.Capture(null);
                    return;
                }

                if (viewModel.ClickThrough)
                {
                    DealWithClickThrough(containsMouse || this.IsMouseOver);
                    return;
                }

                if (this.IsMouseOver)
                {
                    viewModel.OnMouseEnter_Leave(false);
                    return;
                }
                viewModel.OnMouseEnter_Leave(!containsMouse);
            });
        }

        //The key can be changed while the overlay is open
        private void ClickThrough_ToolTipOpening(object sender, ToolTipEventArgs e)
            => ((FrameworkElement)sender).ToolTip = settings.OverlaySettings.GetClickThroughText();

        private void DealWithClickThrough(bool isMouseOver)
        {
            if (isMouseOver == false)
            {
                if (_isTransparent == false)
                {
                    this.SetWindowExTransparent();
                    _isTransparent = true;
                    viewModel.OnMouseEnter_Leave(true);
                    return;
                }
                return;
            }

            if (_isTransparent == false || !KeyHelper.IsHeld(settings.OverlaySettings.ClickThroughKey))
                return;

            this.SetWindowNormal();
            _isTransparent = false;
            viewModel.OnMouseEnter_Leave(false);
        }

        private void SetRect()
        {
            if (!IsOnScreen)
                return;

            //PointToScreen and the mouse position are in device pixels, so the size is taken in device pixels too.
            //Width and Height are device-independent, which is smaller than the screen area at scales above 100%
            windowRect = ScreenRectOf(this);
            //Buffer around the window so the resize borders can still be reached
            windowRect.Inflate(20, 20);
        }

        /// <summary>
        /// The screen rectangle of an open popup, or Rect.Empty when it is closed.
        /// Popup content is a separate window, so the window's own bounds do not include it
        /// </summary>
        private static Rect GetPopupRect(Popup popup)
        {
            if (popup.IsOpen == false || popup.Child is not FrameworkElement child || child.IsVisible == false
                || PresentationSource.FromVisual(child) == null)
                return Rect.Empty;

            var rect = ScreenRectOf(child);
            rect.Inflate(20, 20);
            return rect;
        }

        /// <summary>
        /// A popup that closes when clicking elsewhere captures the mouse until then, and stays open wherever the pointer goes.
        /// Something being dragged in the popup has the capture instead, so that isn't interrupted
        /// </summary>
        private bool HasLeftPopup(double x, double y)
        {
            //The other overlays can have popups open too
            if (Mouse.Captured is not FrameworkElement captured
                || LogicalTreeHelper.GetParent(captured) is not Popup popup
                || GetWindow(popup) != this
                || PresentationSource.FromVisual(captured) == null)
                return false;

            var rect = ScreenRectOf(captured);
            rect.Inflate(20, 20);
            return !rect.Contains(x, y);
        }

        private static Rect ScreenRectOf(Visual element)
        {
            var topLeft = element.PointToScreen(new Point(0, 0));
            var bottomRight = element.PointToScreen(new Point(((FrameworkElement)element).ActualWidth, ((FrameworkElement)element).ActualHeight));
            return new Rect(topLeft, bottomRight);
        }

        private async void PopOut_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (IsLoaded == false)
                return;

            await Task.Delay(100);
            if (!IsOnScreen)
                return;

            SetRect();
            AdjustPopout();
        }

        private void PopOut_LocationChanged(object sender, EventArgs e)
        {
            if (IsLoaded == false)
                return;
            SetRect();
            AdjustPopout();
        }

        private void AdjustPopout()
        {
            double placementTargetWidth = PopOut.ActualWidth;
            double toolTipWidth = ToolBarPopUp.Width;
            ToolBarPopUp.HorizontalOffset = ToolBarPopUp.HorizontalOffset + 1;
            ToolBarPopUp.HorizontalOffset = (placementTargetWidth / 2.0) - (toolTipWidth / 2.0);
        }
    }
}