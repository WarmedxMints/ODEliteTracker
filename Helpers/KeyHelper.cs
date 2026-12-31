using ODEliteTracker.Localisation;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Input;

namespace ODEliteTracker.Helpers
{
    public static class KeyHelper
    {
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int virtualKey);
        [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")] private static extern uint MapVirtualKey(uint code, uint mapType);
        [DllImport("user32.dll", EntryPoint = "GetKeyNameTextW", CharSet = CharSet.Unicode)] private static extern int GetKeyNameText(int scanCode, StringBuilder name, int size);

        /// <summary>Whether a key is held, whichever program has the keyboard.</summary>
        public static bool IsHeld(Key key) => (GetAsyncKeyState(KeyInterop.VirtualKeyFromKey(key)) & 0x8000) != 0;

        public static bool IsHeld(MouseButton button) => (GetAsyncKeyState(button switch
        {
            MouseButton.Left => 1,
            MouseButton.Right => 2,
            MouseButton.Middle => 4,
            MouseButton.XButton1 => 5,
            _ => 6,
        }) & 0x8000) != 0;

        /// <summary>What is written on the key. Windows has the same name for the left and right of some.</summary>
        public static string GetName(Key key) => key switch
        {
            Key.LeftShift => Loc.Get("Left Shift"),
            Key.RightShift => Loc.Get("Right Shift"),
            Key.LeftCtrl => Loc.Get("Left Ctrl"),
            Key.RightCtrl => Loc.Get("Right Ctrl"),
            Key.LeftAlt => Loc.Get("Left Alt"),
            Key.RightAlt => Loc.Get("Right Alt"),
            _ => GetWindowsName(key),
        };

        private static string GetWindowsName(Key key)
        {
            var scanCode = MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(key), 0);
            // These share a code with the number pad and are told apart by another bit
            var isExtended = key is Key.Up or Key.Down or Key.Left or Key.Right or Key.Insert or Key.Delete
                or Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.Divide or Key.NumLock or Key.Apps;

            var name = new StringBuilder(64);
            return scanCode != 0 && GetKeyNameText((int)(scanCode << 16) | (isExtended ? 1 << 24 : 0), name, name.Capacity) > 0
                ? name.ToString()
                : key.ToString();
        }
    }
}
