using ODEliteTracker.Localisation;
using ODMVVM.Commands;
using ODMVVM.Helpers.Mining;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Mining
{
    /// <summary>How to mine something in one kind of ring.</summary>
    /// <param name="LaserTip">What it means, in full. Null if lasers are no use.</param>
    /// <param name="CoreTip">Null if it never has cores.</param>
    public sealed record MiningCellVM(string? LaserTip, string? CoreTip)
    {
        public bool HasLaser => LaserTip is not null;
        public bool HasCore => CoreTip is not null;
        public bool IsEmpty => !HasLaser && !HasCore;
    }

    public sealed class MiningGuideRowVM(MiningMineral mineral, Action<MiningMineral> find)
    {
        public MiningMineral Mineral => mineral;
        public string Name => mineral.Name;
        public bool HasHotspots => mineral.HasHotspots;
        public MiningCellVM Rocky { get; } = CreateCell(mineral, RingKind.Rocky);
        public MiningCellVM MetalRich { get; } = CreateCell(mineral, RingKind.MetalRich);
        public MiningCellVM Metallic { get; } = CreateCell(mineral, RingKind.Metallic);
        public MiningCellVM Icy { get; } = CreateCell(mineral, RingKind.Icy);
        public ICommand FindCommand { get; } = new ODRelayCommand(_ => find(mineral));

        private static MiningCellVM CreateCell(MiningMineral mineral, RingKind ring)
        {
            if (mineral.GetYield(ring) is not { } found)
                return new(null, null);

            var name = MiningText.GetName(ring);
            string? laser = null, core = null;

            if (found.Methods.HasFlag(MiningMethods.Laser))
            {
                laser = Loc.Format($"{name} rings: use mining lasers.");
                laser += "\n" + (found.Methods.HasFlag(MiningMethods.Surface)
                    ? Loc.Get("It can also be in surface and subsurface deposits.")
                    : Loc.Get("It can also be in subsurface deposits."));
                // The chance is of any rock having it, so it says nothing about the cores
                if (found.Chance is { } chance)
                    laser += "\n" + Loc.Format($"About {chance:0.#} in 100 rocks have some, outside a hotspot.");
            }
            if (found.Methods.HasFlag(MiningMethods.Core))
            {
                core = Loc.Format($"{name} rings: look for rocks with a core, and crack them open.");
                if (found.Methods == MiningMethods.Core)
                    core += "\n" + (found.Chance is { } chance
                        ? Loc.Format($"Lasers won't get any. Only about {chance * 10:0.#} in 1,000 rocks have it outside a hotspot, so go to one if there are any.")
                        : Loc.Get("Lasers won't get any."));
            }
            return new(laser, core);
        }
    }

    /// <summary>What can be mined in each kind of ring, and what the words mean.</summary>
    public sealed class MiningGuideVM : ODObservableObject
    {
        private readonly List<MiningGuideRowVM> all;

        public MiningGuideVM(Action<MiningMineral> find)
        {
            all = [.. MiningGuide.Minerals.Select(x => new MiningGuideRowVM(x, find))];
            ring = Rings[0];
            method = Methods[0];
            Update();
        }

        public IReadOnlyList<ChoiceVM<RingKind?>> Rings { get; } =
            [new(null, Loc.Get("Any ring")), .. new[] { RingKind.Rocky, RingKind.MetalRich, RingKind.Metallic, RingKind.Icy }.Select(x => new ChoiceVM<RingKind?>(x, MiningText.GetName(x)))];
        private ChoiceVM<RingKind?> ring;
        public ChoiceVM<RingKind?> Ring
        {
            get => ring;
            set
            {
                if (value is null)
                    return;
                ring = value;
                Update();
            }
        }

        public IReadOnlyList<ChoiceVM<MiningMethods>> Methods { get; } =
            [new(MiningMethods.Laser | MiningMethods.Core, Loc.Get("Any way")), new(MiningMethods.Laser, Loc.Get("Lasers")), new(MiningMethods.Core, Loc.Get("Cores"))];
        private ChoiceVM<MiningMethods> method;
        public ChoiceVM<MiningMethods> Method
        {
            get => method;
            set
            {
                if (value is null)
                    return;
                method = value;
                Update();
            }
        }

        private bool hotspotsOnly;
        public bool HotspotsOnly
        {
            get => hotspotsOnly;
            set
            {
                hotspotsOnly = value;
                Update();
            }
        }

        public IReadOnlyList<MiningGuideRowVM> Rows { get; private set; } = [];

        private void Update()
        {
            Rows = [.. all.Where(x => (x.HasHotspots || !hotspotsOnly)
                                      && x.Mineral.Yields.Any(y => (ring.Value is null || y.Ring == ring.Value) && (y.Methods & method.Value) != 0))];
            OnPropertyChanged(nameof(Rows));
        }
    }
}
