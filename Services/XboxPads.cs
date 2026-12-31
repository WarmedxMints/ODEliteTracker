using System.Globalization;
using System.Runtime.InteropServices;

namespace ODEliteTracker.Services
{
    /// <summary>
    /// Xbox pads. Windows only gives their buttons to the program in front through DirectInput, which is the game, and has both triggers on one axis.
    /// XInput gives them all to anything that asks. Every pad counts as the same one.
    /// </summary>
    internal sealed class XboxPads
    {
        public static readonly Guid Id = new("6a1f0c52-7d3b-4e55-9c1e-2f8b0d47a9e3");
        public const string Name = "Xbox controller";

        private const int Pads = 4;
        /// <summary>Out of 255. Further apart than a finger shakes, so holding one part way doesn't press it over and over.</summary>
        private const byte PressedAt = 90;
        private const byte LetGoAt = 50;

        /// <summary>The bit of each button, and the number DirectInput has for it.</summary>
        private static readonly (int Bit, int Button)[] buttons =
        [
            (0x1000, 1), (0x2000, 2), (0x4000, 3), (0x8000, 4), // A, B, X, Y
            (0x0100, 5), (0x0200, 6), // The bumpers
            (0x0020, 7), (0x0010, 8), // View and menu
            (0x0040, 9), (0x0080, 10), // The sticks
            (0x0001, ControllerButton.FromHat(0, 0)), (0x0008, ControllerButton.FromHat(0, 1)),
            (0x0002, ControllerButton.FromHat(0, 2)), (0x0004, ControllerButton.FromHat(0, 3)),
        ];

        /// <summary>Every button there is.</summary>
        public static IReadOnlyList<int> AllButtons { get; } = [.. buttons.Select(x => x.Button), ControllerButton.LeftTrigger, ControllerButton.RightTrigger];

        [StructLayout(LayoutKind.Sequential)]
        private struct State
        {
            public uint Packet;
            public ushort Buttons;
            public byte LeftTrigger;
            public byte RightTrigger;
            public short LeftX;
            public short LeftY;
            public short RightX;
            public short RightY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RawDevice
        {
            public IntPtr Handle;
            public uint Type;
        }

        private const uint DeviceName = 0x20000007;

        [DllImport("xinput1_4.dll")]
        private static extern uint XInputGetState(uint pad, out State state);
        [DllImport("user32.dll")]
        private static extern uint GetRawInputDeviceList([Out] RawDevice[]? devices, ref uint count, uint size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetRawInputDeviceInfoW(IntPtr device, uint command, [Out] char[]? data, ref uint size);

        private readonly bool[] isConnected = new bool[Pads];
        private readonly bool[] isLeftPulled = new bool[Pads];
        private readonly bool[] isRightPulled = new bool[Pads];
        private bool isMissing;

        /// <summary>Looks for pads that were turned on. Not every time, as asking about one that isn't there is slow.</summary>
        public void LookForNew()
        {
            for (var i = 0; i < Pads; i++)
                isConnected[i] = isConnected[i] || Get(i) != null;
        }

        /// <returns>The buttons that are held on any pad.</returns>
        public HashSet<int> Read()
        {
            var held = new HashSet<int>();
            for (var i = 0; i < Pads; i++)
            {
                var state = isConnected[i] ? Get(i) : null;
                isConnected[i] = state != null;

                foreach (var (bit, button) in buttons)
                {
                    if (((state?.Buttons ?? 0) & bit) != 0)
                        held.Add(button);
                }

                isLeftPulled[i] = (state?.LeftTrigger ?? 0) >= (isLeftPulled[i] ? LetGoAt : PressedAt);
                isRightPulled[i] = (state?.RightTrigger ?? 0) >= (isRightPulled[i] ? LetGoAt : PressedAt);
                if (isLeftPulled[i])
                    held.Add(ControllerButton.LeftTrigger);
                if (isRightPulled[i])
                    held.Add(ControllerButton.RightTrigger);
            }
            return held;
        }

        /// <summary>
        /// The product IDs, as DirectInput has them, of what is an Xbox pad. It has those too, and reading one both ways would look like two buttons.
        /// </summary>
        public HashSet<uint> GetProducts()
        {
            var products = new HashSet<uint>();
            var count = 0u;
            var size = (uint)Marshal.SizeOf<RawDevice>();
            if (isMissing || GetRawInputDeviceList(null, ref count, size) != 0 || count == 0)
                return products;

            var devices = new RawDevice[count];
            var found = GetRawInputDeviceList(devices, ref count, size);
            if (found == uint.MaxValue)
                return products;

            foreach (var device in devices.Take((int)found))
            {
                var length = 0u;
                if (GetRawInputDeviceInfoW(device.Handle, DeviceName, null, ref length) != 0 || length == 0)
                    continue;
                var name = new char[length];
                if (GetRawInputDeviceInfoW(device.Handle, DeviceName, name, ref length) is 0 or uint.MaxValue)
                    continue;

                // Such as "\\\\?\\HID#VID_045E&PID_02FF&IG_00#...", where only these have the IG
                var text = new string(name).TrimEnd('\0').ToUpperInvariant();
                if (text.Contains("IG_") && GetId(text, "VID_") is { } maker && GetId(text, "PID_") is { } product)
                    products.Add(product << 16 | maker);
            }
            return products;
        }

        private static uint? GetId(string text, string name)
        {
            var at = text.IndexOf(name, StringComparison.Ordinal);
            return at >= 0 && at + name.Length + 4 <= text.Length
                && uint.TryParse(text.AsSpan(at + name.Length, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var id) ? id : null;
        }

        private State? Get(int pad)
        {
            if (isMissing)
                return null;
            try
            {
                return XInputGetState((uint)pad, out var state) == 0 ? state : null;
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
            {
                isMissing = true;
                return null;
            }
        }
    }
}
