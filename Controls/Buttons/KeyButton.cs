using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ODEliteTracker.Controls.Buttons
{
    /// <summary>Shows a key. Once selected, the next key pressed replaces it.</summary>
    public sealed class KeyButton : Button
    {
        public static readonly DependencyProperty SelectedKeyProperty = DependencyProperty.Register(
            nameof(SelectedKey), typeof(Key), typeof(KeyButton),
            new FrameworkPropertyMetadata(Key.None, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((KeyButton)d).UpdateText()));

        public Key SelectedKey
        {
            get => (Key)GetValue(SelectedKeyProperty);
            set => SetValue(SelectedKeyProperty, value);
        }

        private bool isListening;
        private Key pressed;

        protected override void OnClick()
        {
            base.OnClick();
            Focus();
            pressed = Key.None;
            isListening = true;
            UpdateText();
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (!isListening)
            {
                base.OnPreviewKeyDown(e);
                return;
            }

            e.Handled = true;
            var key = GetKey(e);
            if (key == Key.Escape)
                Stop();
            // The Windows keys open the Start menu
            else if (key is not (Key.None or Key.LWin or Key.RWin))
                pressed = key;
        }

        protected override void OnPreviewKeyUp(KeyEventArgs e)
        {
            if (!isListening)
            {
                base.OnPreviewKeyUp(e);
                return;
            }

            e.Handled = true;
            if (pressed == Key.None)
                return;

            // Not until it is let go, as Alt Gr is sent as Left Ctrl and then Right Alt
            SetCurrentValue(SelectedKeyProperty, pressed);
            Stop();
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            Stop();
        }

        private void Stop()
        {
            isListening = false;
            UpdateText();
        }

        private void UpdateText() => Content = isListening ? Loc.Get("Press a key") : KeyHelper.GetName(SelectedKey);

        internal static Key GetKey(KeyEventArgs e) => e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            Key.DeadCharProcessed => e.DeadCharProcessedKey,
            _ => e.Key,
        };
    }
}
