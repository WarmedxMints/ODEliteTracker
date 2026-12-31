using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ODEliteTracker.Controls.Buttons
{
    /// <summary>Shows a key or button. Once selected, the next one pressed on the keyboard or any controller replaces it, or two if one is held.</summary>
    public sealed class ControlInputButton : Button
    {
        public static readonly DependencyProperty InputProperty = DependencyProperty.Register(
            nameof(Input), typeof(ControlInput), typeof(ControlInputButton),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((ControlInputButton)d).UpdateText()));

        public ControlInput? Input
        {
            get => (ControlInput?)GetValue(InputProperty);
            set => SetValue(InputProperty, value);
        }

        /// <summary>Whether a mouse button can be picked, by clicking on this again.</summary>
        public bool AllowMouse { get; set; }

        /// <summary>Whether one of them is waiting for a press, which isn't meant to do anything else.</summary>
        public static bool IsAnyListening => listening != null;

        private const double IconSize = 38;

        private static ControlInputButton? listening;
        /// <summary>Pressed and not let go yet, so another can still be pressed with it.</summary>
        private ControlInput? first;

        public ControlInputButton()
        {
            UpdateText();
            Unloaded += (_, _) =>
            {
                Stop();
                ControllerReader.Shared.Stop(this);
            };
            // Opening the controllers takes a moment, so they are ready before this is clicked
            IsVisibleChanged += (_, _) =>
            {
                if (IsVisible)
                    ControllerReader.Shared.Start(this);
                else
                    ControllerReader.Shared.Stop(this);
            };
        }

        private bool IsListening => listening == this;

        protected override void OnClick()
        {
            base.OnClick();
            Focus();
            if (IsListening)
                return;

            listening?.Stop();
            first = null;
            listening = this;
            ControllerReader.Shared.Changed += OnControllerChanged;
            UpdateText();
        }

        private void OnControllerChanged(ControllerButton button, bool isPressed) => Dispatcher.BeginInvoke(() =>
        {
            if (!IsListening)
                return;

            var input = new ControlInput { Controller = button };
            if (isPressed)
                OnPressed(input);
            else
                OnLetGo(input);
        });

        private void OnPressed(ControlInput input)
        {
            // Keys repeat while held
            if (first == input)
                return;

            // Alt Gr is sent as Left Ctrl and then Right Alt
            if (first == null || (first.Key == Key.LeftCtrl && input.Key == Key.RightAlt))
            {
                first = input;
                UpdateText();
                return;
            }
            Pick(input with { Modifier = first });
        }

        private void OnLetGo(ControlInput input)
        {
            if (first == input)
                Pick(first);
        }

        protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
        {
            if (!IsListening || !AllowMouse)
            {
                base.OnPreviewMouseDown(e);
                return;
            }

            e.Handled = true;
            Pick(new() { Mouse = e.ChangedButton, Modifier = first });
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonUp(e);
            // Letting go of the right button after picking it isn't to remove it
            if (Input?.Mouse == MouseButton.Right && justPicked)
            {
                justPicked = false;
                return;
            }

            e.Handled = true;
            Pick(null);
        }

        private bool justPicked;

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (!IsListening)
            {
                base.OnPreviewKeyDown(e);
                return;
            }

            e.Handled = true;
            var key = KeyButton.GetKey(e);
            if (key == Key.Escape)
                Stop();
            // The Windows keys open the Start menu
            else if (key is not (Key.None or Key.LWin or Key.RWin))
                OnPressed(new() { Key = key });
        }

        protected override void OnPreviewKeyUp(KeyEventArgs e)
        {
            if (!IsListening)
            {
                base.OnPreviewKeyUp(e);
                return;
            }

            e.Handled = true;
            OnLetGo(new() { Key = KeyButton.GetKey(e) });
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            Stop();
        }

        private void Pick(ControlInput? input)
        {
            justPicked = input != null;
            SetCurrentValue(InputProperty, input);
            Stop();
            UpdateText();
        }

        private void Stop()
        {
            if (!IsListening)
                return;

            listening = null;
            first = null;
            ControllerReader.Shared.Changed -= OnControllerChanged;
            UpdateText();
        }

        private void UpdateText()
        {
            var name = !IsListening ? Input?.GetName() ?? Loc.Get("Not set") : first == null ? Loc.Get("Press one") : $"{first.GetName()} + ...";
            AutomationProperties.SetName(this, name);
            if ((IsListening ? first : Input) is { } shown)
                Content = GetPicture(shown, IsListening);
            else
                Content = name;

            var how = Loc.Get("Select this, then press a key or a controller button. Esc keeps the current one, and a right click removes it.") + "\n" + Loc.Get("To use two together, hold one and press the other.");
            if (AllowMouse)
                how += "\n" + Loc.Get("For a mouse button, click here again with it.");
            ToolTip = string.Join('\n', [.. Input == null ? Array.Empty<string>() : [Input.GetName(), .. Input.GetDevices()], how]);
        }

        /// <summary>The icons of what is picked, with the name of any that has none.</summary>
        private static StackPanel GetPicture(ControlInput input, bool wantsAnother)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            if (input.Modifier is { } modifier)
            {
                Add(modifier);
                AddText(" + ");
            }
            Add(input.Main);
            if (wantsAnother)
                AddText(" + ...");
            return panel;

            void Add(ControlInput one)
            {
                if (ControlIcons.Get(one) is not { } icon)
                {
                    AddText(one.GetName());
                    return;
                }

                // They have room around them, which would make the button taller
                var image = new Image { Source = icon, Width = IconSize, Height = IconSize, Margin = new Thickness(-3, -9, -3, -9) };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                panel.Children.Add(image);
            }

            // Without the app's own style, so it takes the button's colour
            void AddText(string text) => panel.Children.Add(new TextBlock { Text = text, Style = null, VerticalAlignment = VerticalAlignment.Center });
        }
    }
}
