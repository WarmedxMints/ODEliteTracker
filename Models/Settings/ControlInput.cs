using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Services;
using System.Windows.Input;

namespace ODEliteTracker.Models.Settings
{
    /// <summary>A key, a mouse button or a button on a controller, picked to do something. It can need another held with it.</summary>
    public sealed record ControlInput
    {
        public Key Key { get; init; }
        public MouseButton? Mouse { get; init; }
        public ControllerButton? Controller { get; init; }
        /// <summary>What has to be held first, if anything.</summary>
        public ControlInput? Modifier { get; init; }

        /// <summary>By itself, without what is held with it.</summary>
        internal ControlInput Main => Modifier == null ? this : this with { Modifier = null };

        internal bool IsHeld()
        {
            if (Controller is { } controller)
                return ControllerReader.Shared.IsHeld(controller);
            return Mouse is { } mouse ? KeyHelper.IsHeld(mouse) : Key != Key.None && KeyHelper.IsHeld(Key);
        }

        internal string GetName() => Modifier is { } modifier ? $"{modifier.GetName()} + {GetMainName()}" : GetMainName();

        /// <summary>The controllers it is on.</summary>
        internal IEnumerable<string> GetDevices()
            => new[] { Modifier?.Controller, Controller }.OfType<ControllerButton>().Select(x => x.DeviceName).Distinct();

        private string GetMainName()
        {
            if (Mouse is { } mouse)
            {
                return mouse switch
                {
                    MouseButton.Left => Loc.Get("Left Mouse"),
                    MouseButton.Right => Loc.Get("Right Mouse"),
                    MouseButton.Middle => Loc.Get("Middle Mouse"),
                    _ => Loc.Format($"Mouse {(int)mouse + 1}"),
                };
            }

            if (Controller is not { } controller)
                return KeyHelper.GetName(Key);
            if (controller.Button < ControllerButton.FirstHat)
                return Loc.Format($"Button {controller.Button}");
            if (controller.Button == ControllerButton.LeftTrigger)
                return Loc.Get("Left Trigger");
            if (controller.Button == ControllerButton.RightTrigger)
                return Loc.Get("Right Trigger");

            var hat = controller.Button - ControllerButton.FirstHat;
            var number = hat / 4 + 1;
            return (hat % 4) switch
            {
                0 => Loc.Format($"Hat {number} Up"),
                1 => Loc.Format($"Hat {number} Right"),
                2 => Loc.Format($"Hat {number} Down"),
                _ => Loc.Format($"Hat {number} Left"),
            };
        }
    }
}
