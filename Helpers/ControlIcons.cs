using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ODEliteTracker.Helpers
{
    /// <summary>Pictures of keys, mouse buttons and Xbox pad buttons.</summary>
    public static class ControlIcons
    {
        private static readonly Dictionary<string, ImageSource> loaded = [];

        /// <summary>
        /// The picture of an input, without what is held with it. None if there isn't one, or if it would look the same as another key,
        /// such as Shift on the left and right or a number on the number pad.
        /// </summary>
        public static ImageSource? Get(ControlInput input) => GetName(input) is { } name ? Load(name) : null;

        private static string? GetName(ControlInput input)
        {
            if (input.Controller is { } controller)
                return controller.Device == XboxPads.Id ? GetPadName(controller.Button) : null;

            return input.Mouse switch
            {
                null => GetKeyName(input.Key),
                MouseButton.Left => "Mouse_Left",
                MouseButton.Right => "Mouse_Right",
                MouseButton.Middle => "Mouse_Middle",
                _ => null,
            };
        }

        private static string? GetPadName(int button) => button switch
        {
            1 => "Pad_A",
            2 => "Pad_B",
            3 => "Pad_X",
            4 => "Pad_Y",
            5 => "Pad_LB",
            6 => "Pad_RB",
            7 => "Pad_View",
            8 => "Pad_Menu",
            9 => "Pad_Left_Stick_Click",
            10 => "Pad_Right_Stick_Click",
            ControllerButton.LeftTrigger => "Pad_LT",
            ControllerButton.RightTrigger => "Pad_RT",
            ControllerButton.FirstHat => "Pad_Dpad_Up",
            ControllerButton.FirstHat + 1 => "Pad_Dpad_Right",
            ControllerButton.FirstHat + 2 => "Pad_Dpad_Down",
            ControllerButton.FirstHat + 3 => "Pad_Dpad_Left",
            _ => null,
        };

        private static string? GetKeyName(Key key) => key switch
        {
            >= Key.F1 and <= Key.F12 => $"Key_F{key - Key.F1 + 1}",
            Key.Up => "Key_Arrow_Up",
            Key.Down => "Key_Arrow_Down",
            Key.Left => "Key_Arrow_Left",
            Key.Right => "Key_Arrow_Right",
            Key.Back => "Key_Backspace",
            Key.CapsLock => "Key_Caps_Lock",
            Key.Delete => "Key_Del",
            Key.End => "Key_End",
            Key.Enter => "Key_Enter",
            Key.Home => "Key_Home",
            Key.Insert => "Key_Insert",
            Key.NumLock => "Key_Num_Lock",
            Key.PageDown => "Key_Page_Down",
            Key.PageUp => "Key_Page_Up",
            Key.PrintScreen => "Key_Print_Screen",
            Key.Space => "Key_Space",
            Key.Tab => "Key_Tab",
            // The rest depend on the keyboard's language, so go by what is written on them
            _ => KeyHelper.GetName(key) switch
            {
                [(>= 'A' and <= 'Z') or (>= '0' and <= '9')] name => $"Key_{name}",
                "-" => "Key_Minus",
                "[" => "Key_Bracket_Left",
                "]" => "Key_Bracket_Right",
                ";" => "Key_Semicolon",
                "\\" => "Key_Slash",
                _ => null,
            },
        };

        private static ImageSource Load(string name)
        {
            if (loaded.TryGetValue(name, out var image))
                return image;

            image = new BitmapImage(new Uri($"pack://application:,,,/ODEliteTracker;component/Assets/Icons/Controls/{name}.png"));
            image.Freeze();
            return loaded[name] = image;
        }
    }
}
