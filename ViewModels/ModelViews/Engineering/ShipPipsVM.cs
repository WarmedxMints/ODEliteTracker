using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    /// <summary>What one of the four places for a pip has in it.</summary>
    public enum ShipPip
    {
        Empty,
        Half,
        Full,
        /// <summary>From another player on board. These are blue in the game.</summary>
        Crew
    }

    /// <summary>The pips of one part of the power distributor.</summary>
    public sealed class ShipPipSystemVM : ODObservableObject
    {
        internal ShipPipSystemVM(string name, string tip, Action<ShipPipSystemVM> add, Action<ShipPipSystemVM> changeCrew)
        {
            Name = name;
            Tip = tip;
            AddCommand = new ODRelayCommand(_ => add(this));
            CrewCommand = new ODRelayCommand(_ => changeCrew(this));
        }

        public string Name { get; }
        public string Tip { get; }
        public ICommand AddCommand { get; }
        public ICommand CrewCommand { get; }

        //Pips move in halves, so its own are counted in those
        internal int Halves { get; set; } = ShipPipsVM.Reset;
        internal int Crew { get; set; }
        internal int Room => ShipPips.Most * 2 - Halves - Crew * 2;
        internal double Total => Halves / 2d + Crew;

        public IReadOnlyList<ShipPip> Pips { get; private set; } = [];
        public string CrewText { get; private set; } = string.Empty;
        public string CrewTip { get; private set; } = string.Empty;

        internal void Update(int spareCrew)
        {
            Pips = [.. Enumerable.Repeat(ShipPip.Full, Halves / 2), .. Enumerable.Repeat(ShipPip.Half, Halves % 2), .. Enumerable.Repeat(ShipPip.Crew, Crew),
                    .. Enumerable.Repeat(ShipPip.Empty, ShipPips.Most - (Halves + 1) / 2 - Crew)];

            var canAdd = spareCrew > 0 && Room >= 2;
            CrewText = canAdd || Crew == 0 ? "+" : "\u2212";
            CrewTip = canAdd ? Loc.Count(spareCrew, $"Adds a crew pip to {Name}. There is {spareCrew} left", $"Adds a crew pip to {Name}. There are {spareCrew} left")
                    : Crew > 0 ? Loc.Format($"Takes the crew pips back from {Name}")
                    : spareCrew == 0 ? Loc.Get("The crew pips are all in use")
                    : Loc.Format($"{Name} has no room for a crew pip");

            OnPropertyChanged(nameof(Pips));
            OnPropertyChanged(nameof(CrewText));
            OnPropertyChanged(nameof(CrewTip));
        }
    }

    /// <summary>The power distributor's pips in the ship editor. They work in the same way as in the game.</summary>
    public sealed class ShipPipsVM : ODObservableObject
    {
        /// <summary>2 pips, in halves.</summary>
        internal const int Reset = 4;

        private readonly Action onChanged;
        private int crewSeats;

        public ShipPipsVM(Action onChanged)
        {
            this.onChanged = onChanged;

            Systems =
            [
                new(Loc.Get("SYS"), Loc.Get("Click to move a pip to systems. They make the shields stop more damage and come back faster"), Add, ChangeCrew),
                new(Loc.Get("ENG"), Loc.Get("Click to move a pip to engines. They make the ship faster and able to boost more often"), Add, ChangeCrew),
                new(Loc.Get("WEP"), Loc.Get("Click to move a pip to weapons. They let the weapons fire for longer"), Add, ChangeCrew)
            ];
            ResetCommand = new ODRelayCommand(_ => ResetPips());
            Update();
        }

        public IReadOnlyList<ShipPipSystemVM> Systems { get; }
        public ICommand ResetCommand { get; }
        /// <summary>The ship has a seat for another player.</summary>
        public bool HasCrew => crewSeats > 0;

        internal ShipPips Pips => new(Systems[0].Total, Systems[1].Total, Systems[2].Total);

        /// <param name="seats">Including the commander's.</param>
        internal void SetCrewSeats(int seats)
        {
            crewSeats = Math.Max(0, seats - 1);

            //The last ship may have had more
            while (Systems.Sum(x => x.Crew) > crewSeats)
                Systems.Last(x => x.Crew > 0).Crew--;

            Update();
        }

        private void Add(ShipPipSystemVM system)
        {
            //Half of it comes from each of the others. If there is only room for a half, it comes from one that has a half
            var others = Systems.Where(x => x != system).OrderByDescending(x => x.Halves % 2).ToList();

            for (var i = 0; i < 2 && system.Room > 0; i++)
            {
                var from = others[i].Halves > 0 ? others[i] : others[1 - i];

                if (from.Halves == 0)
                    break;

                from.Halves--;
                system.Halves++;
            }

            OnPipsChanged();
        }

        private void ChangeCrew(ShipPipSystemVM system)
        {
            if (Systems.Sum(x => x.Crew) < crewSeats && system.Room >= 2)
                system.Crew++;
            else
                system.Crew = 0;

            OnPipsChanged();
        }

        private void ResetPips()
        {
            foreach (var system in Systems)
                (system.Halves, system.Crew) = (Reset, 0);

            OnPipsChanged();
        }

        private void OnPipsChanged()
        {
            Update();
            onChanged();
        }

        private void Update()
        {
            var spare = crewSeats - Systems.Sum(x => x.Crew);

            foreach (var system in Systems)
                system.Update(spare);

            OnPropertyChanged(nameof(HasCrew));
        }
    }
}
