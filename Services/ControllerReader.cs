using System.Collections.Concurrent;
using System.Diagnostics;
using Vortice.DirectInput;

namespace ODEliteTracker.Services
{
    /// <summary>
    /// A button on a joystick, throttle or pad. Buttons count from 1, a hat's directions come after <see cref="FirstHat"/>, and an Xbox pad's triggers
    /// are <see cref="LeftTrigger"/> and <see cref="RightTrigger"/>.
    /// </summary>
    public sealed record ControllerButton(Guid Device, string DeviceName, int Button)
    {
        public const int FirstHat = 1000;
        public const int LeftTrigger = 2000;
        public const int RightTrigger = 2001;

        public static int FromHat(int hat, int direction) => FirstHat + hat * 4 + direction;
    }

    /// <summary>
    /// Says when a button is pressed or let go on any controller, whichever program is in front. The controllers are shared, so the game still gets it all.
    /// Only runs while something wants it.
    /// </summary>
    public sealed class ControllerReader
    {
        private const int ReadEvery = 20;
        private const int LookForNewEvery = 5000;
        /// <summary>Switches that are already on can take a moment to show, and they weren't pressed just now.</summary>
        private const int SettleTime = 250;
        /// <summary>Holds what a jittery stick sends while looking for new controllers.</summary>
        private const int BufferSize = 4096;

        private sealed class Device(IDirectInputDevice8 input, Guid id, string name)
        {
            public IDirectInputDevice8 Input => input;
            public Guid Id => id;
            public string Name => name;
            public long OpenedAt { get; } = Environment.TickCount64;
        }

        public static ControllerReader Shared { get; } = new();

        private readonly Lock ownersLock = new();
        private readonly HashSet<object> owners = [];
        private CancellationTokenSource? stopping;

        private readonly ConcurrentDictionary<(Guid Device, int Button), bool> held = [];

        /// <summary>A button, and whether it was pressed. Raised on another thread.</summary>
        public event Action<ControllerButton, bool>? Changed;

        public bool IsHeld(ControllerButton button) => held.ContainsKey((button.Device, button.Button));

        public void Start(object owner)
        {
            lock (ownersLock)
            {
                if (!owners.Add(owner) || stopping != null)
                    return;

                stopping = new();
                var token = stopping.Token;
                new Thread(() => TryRead(token)) { IsBackground = true, Name = "Controllers" }.Start();
            }
        }

        public void Stop(object owner)
        {
            lock (ownersLock)
            {
                if (!owners.Remove(owner) || owners.Count > 0)
                    return;

                stopping?.Cancel();
                stopping = null;
            }
        }

        // On its own, as it can't start at all if DirectInput is missing
        private void TryRead(CancellationToken token)
        {
            try
            {
                Read(token);
            }
            catch (Exception ex)
            {
                // There is still the keyboard and mouse
                Debug.WriteLine(ex);
            }
        }

        private void Read(CancellationToken token)
        {
            var devices = new List<Device>();
            var pads = new XboxPads();
            var startedAt = Environment.TickCount64;
            try
            {
                using var directInput = DInput.DirectInput8Create();
                var lookAt = 0L;

                while (!token.IsCancellationRequested)
                {
                    if (Environment.TickCount64 >= lookAt)
                    {
                        pads.LookForNew();
                        OpenNew(directInput, devices, pads.GetProducts());
                        lookAt = Environment.TickCount64 + LookForNewEvery;
                    }

                    // Backwards, as one that was unplugged is taken out
                    for (var i = devices.Count - 1; i >= 0 && !token.IsCancellationRequested; i--)
                    {
                        if (ReadDevice(devices[i]))
                            continue;
                        devices[i].Input.Dispose();
                        LetGoOfAll(devices[i]);
                        devices.RemoveAt(i);
                    }

                    var pressed = pads.Read();
                    foreach (var button in XboxPads.AllButtons)
                        SetHeld(new(XboxPads.Id, XboxPads.Name, button), pressed.Contains(button), startedAt);

                    token.WaitHandle.WaitOne(ReadEvery);
                }
            }
            finally
            {
                foreach (var device in devices)
                {
                    device.Input.Dispose();
                    LetGoOfAll(device);
                }
                foreach (var button in XboxPads.AllButtons)
                    held.TryRemove((XboxPads.Id, button), out _);
            }
        }

        private static void OpenNew(IDirectInput8 directInput, List<Device> devices, HashSet<uint> xboxProducts)
        {
            foreach (var found in directInput.GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.AttachedOnly))
            {
                // The start of a product's ID is its maker and model
                if (devices.Any(x => x.Id == found.InstanceGuid) || xboxProducts.Contains(BitConverter.ToUInt32(found.ProductGuid.ToByteArray(), 0)))
                    continue;

                IDirectInputDevice8? input = null;
                try
                {
                    input = directInput.CreateDevice(found.InstanceGuid);
                    input.SetDataFormat<RawJoystickState>();
                    input.SetCooperativeLevel(IntPtr.Zero, CooperativeLevel.Background | CooperativeLevel.NonExclusive);
                    input.Properties.BufferSize = BufferSize;
                    if (input.Acquire().Success)
                    {
                        devices.Add(new(input, found.InstanceGuid, string.Join(' ', found.ProductName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))));
                        continue;
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                }
                input?.Dispose();
            }
        }

        private bool ReadDevice(Device device)
        {
            JoystickUpdate[] updates;
            try
            {
                if (device.Input.Poll().Failure)
                    return false;
                // Every change since the last time, so a short press isn't missed
                updates = [.. device.Input.GetBufferedJoystickData()];
            }
            catch (Exception)
            {
                return false;
            }

            foreach (var update in updates)
            {
                if (update.Offset is >= JoystickOffset.Buttons0 and <= JoystickOffset.Buttons127)
                {
                    SetHeld(device, update.Offset - JoystickOffset.Buttons0 + 1, update.Value != 0);
                }
                else if (update.Offset is >= JoystickOffset.PointOfViewControllers0 and <= JoystickOffset.PointOfViewControllers3)
                {
                    // In hundredths of a degree, and -1 in the middle
                    var hat = (update.Offset - JoystickOffset.PointOfViewControllers0) / 4;
                    int? direction = update.Value is >= 0 and < 36000 && update.Value % 9000 == 0 ? update.Value / 9000 : null;

                    for (var i = 0; i < 4; i++)
                    {
                        if (i != direction)
                            SetHeld(device, ControllerButton.FromHat(hat, i), false);
                    }
                    if (direction is { } pushed)
                        SetHeld(device, ControllerButton.FromHat(hat, pushed), true);
                }
            }
            return true;
        }

        private void SetHeld(Device device, int button, bool isHeld) => SetHeld(new(device.Id, device.Name, button), isHeld, device.OpenedAt);

        private void SetHeld(ControllerButton button, bool isHeld, long openedAt)
        {
            if (!(isHeld ? held.TryAdd((button.Device, button.Button), true) : held.TryRemove((button.Device, button.Button), out _)))
                return;

            if (Environment.TickCount64 - openedAt >= SettleTime)
                Changed?.Invoke(button, isHeld);
        }

        private void LetGoOfAll(Device device)
        {
            foreach (var key in held.Keys.Where(x => x.Device == device.Id))
                held.TryRemove(key, out _);
        }
    }
}
