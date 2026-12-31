using Newtonsoft.Json.Linq;
using ODEliteTracker.Controls;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Stores;
using ODMVVM.Docking;
using ODMVVM.ViewModels;
using System.Windows.Media;

namespace ODEliteTracker.ViewModels.PopOuts
{
    public sealed class LandingPadPopOutViewModel : PopOutViewModel
    {
        public LandingPadPopOutViewModel(SharedDataStore sharedData)
        {
            this.sharedData = sharedData;
            this.sharedData.StoreLive += OnStoreLive;
            this.sharedData.AssignedPadChanged += OnAssignedPadChanged;
            pad = sharedData.AssignedPad;
        }

        protected override void Dispose()
        {
            sharedData.StoreLive -= OnStoreLive;
            sharedData.AssignedPadChanged -= OnAssignedPadChanged;
        }

        private readonly SharedDataStore sharedData;
        private AssignedPad? pad;

        public override string Name => Loc.Get("Landing Pad");
        public override bool IsLive => sharedData.IsLive;
        public override ImageSource TitleBarIcon { get; } = AppIcons.ToImage(AppIcons.LandingPad);

        public bool HasPad => pad != null;
        public int PadNumber => pad?.Number ?? 0;
        public string StationName => pad?.StationName ?? string.Empty;
        /// <summary>Null where we don't know for certain where the pads are.</summary>
        public PadPlan? Plan => pad == null ? null : StationPads.GetPlan(pad.Layout, pad.Number);
        public bool HasPlan => Plan != null;
        public bool HasNumberOnly => HasPad && !HasPlan;
        /// <summary>Empty when it isn't known.</summary>
        public string PadSizeText => pad?.Size switch
        {
            PadSize.Small => Loc.Get("Small Pad"),
            PadSize.Medium => Loc.Get("Medium Pad"),
            PadSize.Large => Loc.Get("Large Pad"),
            _ => string.Empty,
        };

        /// <summary>Which side of a colonisation ship to land on. Empty anywhere else.</summary>
        public string DeckText => (pad == null ? null : StationPads.IsBottomDeck(pad.Layout, pad.Number)) switch
        {
            true => Loc.Get("Bottom Deck"),
            false => Loc.Get("Top Deck"),
            _ => string.Empty,
        };

        private bool greenOnLeft;
        public bool GreenOnLeft
        {
            get => greenOnLeft;
            set
            {
                greenOnLeft = value;
                OnPropertyChanged(nameof(GreenOnLeft));
            }
        }

        private void OnAssignedPadChanged(object? sender, AssignedPad? e)
        {
            pad = e;
            OnPropertyChanged(nameof(PadNumber));
            OnPropertyChanged(nameof(StationName));
            OnPropertyChanged(nameof(PadSizeText));
            OnPropertyChanged(nameof(DeckText));
            OnPropertyChanged(nameof(Plan));
            OnPropertyChanged(nameof(HasPad));
            OnPropertyChanged(nameof(HasPlan));
            OnPropertyChanged(nameof(HasNumberOnly));
        }

        private void OnStoreLive(object? sender, bool e)
        {
            if (e)
                OnModelLive();
        }

        protected override void ParamsUpdated()
        {
            GreenOnLeft = AdditionalSettings?.Value<bool?>(nameof(GreenOnLeft)) ?? GreenOnLeft;
        }

        internal override JObject? GetAdditionalSettings() => new() { [nameof(GreenOnLeft)] = GreenOnLeft };

        internal override void OnResetPosition(object? obj) => ODWindowPosition.ResetWindowPosition(Position, 300, 380);
    }
}
