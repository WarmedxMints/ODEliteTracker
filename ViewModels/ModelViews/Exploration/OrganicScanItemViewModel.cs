using ODEliteTracker.Localisation;
using EliteJournalReader;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODExobiology;
using ODMVVM.Extensions;
using ODMVVM.Helpers;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;

namespace ODEliteTracker.ViewModels.ModelViews.Exploration
{
    public sealed class OrganicScanItemViewModel : ODObservableObject
    {
        private readonly OrganicScanItem item;
        private readonly SettingsStore store;
        private readonly SystemBodyVM owner;

        public OrganicScanItemViewModel(OrganicScanItem item, SettingsStore store, SystemBodyVM owner)
        {
            this.item = item;
            this.store = store;
            this.owner = owner;
            Variants = [.. item.Variants.Select(x => new OrganicVariantViewModel(x, this))];
        }
        public bool FilterUnconfired => store.ExoViewSettings.FilterUnconfirmed;
        public OrganicScanItem Item => item;
        public string GenusCodex => Item.GenusCodex;
        public string GenusEnglish
        {
            get
            {
                if (string.IsNullOrEmpty(Item.GenusEnglish))
                    return item.GenusLocalised;

                return Item.GenusEnglish;
            }
        }

        public string SpeciesEnglish
        {
            get
            {
                if (Item is null || string.IsNullOrEmpty(Item.SpeciesEnglish))
                    return item.SpeciesLocalised;

                return Item.SpeciesEnglish;
            }
        }
        public IReadOnlyList<OrganicScanDetails> ScanLocations => item.ScanLocations;
        public ObservableCollection<OrganicVariantViewModel> Variants { get; set; } = [];
        public string SystemName => Item.Body.Owner.Name;
        public string BodyName => Item.Body.BodyName;
        public string ScanStage => Item.ScanStage.GetText();
        public string SpeciesCodex => item.SpeciesCodex;
        /// <summary>What to open in the codex. Only the genus is known for some of them</summary>
        public string CodexPage => string.IsNullOrEmpty(SpeciesCodex) ? GenusCodex : SpeciesCodex;
        public bool WasLogged => Item.WasLogged;
        public DataState DataState => item.DataState;
        public OrganicScanStage ScanStageEnum
        {
            get
            {
                return Item.ScanStage;
            }
        }

        public string Colour
        {
            get
            {
                var variant = Item.Variants.FirstOrDefault(x => x.Confirmed);
                if (variant is null || variant?.Colour == VariantColours.Unknown)
                {
                    return string.Empty;
                }
                return $"{variant?.Colour}";
            }
        }
        public string EnglishName
        {
            get
            {

                var variant = Item.Variants.FirstOrDefault(x => x.Confirmed);
                if (variant is null || variant?.Colour == VariantColours.Unknown)
                {
                    return item.SpeciesLocalised;
                }
                return $"{item.GenusEnglish} {item.SpeciesEnglish} - {variant?.Colour}";
            }
        }
        public string ValueString
        {
            get
            {
                if (Info is null)
                    return string.Empty;

                return EliteHelpers.FormatNumber(HasFirstBonus ? Value * 5 : Value);
            }
        }
        /// <summary>Only a sample says if it was logged before. Until then the bonus is a guess, which the user can turn off</summary>
        public bool HasFirstBonus
        {
            get
            {
                if (owner.WasFootfalled || store.ExoViewSettings.ShowBaseValues)
                    return item.IsFirstLogged;
                return true;
            }
        }
        public long Value => Info?.Value ?? 0;
        public string Region => Item.Body.Owner.Region.Name;
        public string BonusString => EliteHelpers.FormatNumber(Bonus);
        public long Bonus => Item.Body.WasMapped ? 0 : Item.ScanTime < OrganicValues.NewPriceDate ? Value : Value * 4;
        public string EstimatedValue => Item.TotalValue == 0 ? string.Empty : Item.TotalValue.ToString("N0");
        public OrganicInfoViewModel? Info => Item.Info is null ? null : new(Item.Info);
        public bool IsLessLikely => Item.IsLessLikely;
        /// <summary>Null when there is nothing to say</summary>
        public string? LessLikelyText => IsLessLikely
            ? Loc.Format($"Less likely here, as it needs to be lit by: {string.Join(", ", Item.Variants.Select(x => x.StarType.GetText()).Distinct())}")
            : null;
        public bool UnConfirmed => Item.ScanStage == OrganicScanStage.Prediction && Item.Body.ScanState == Models.Galaxy.ScanState.Dss;
        public bool Filter
        {
            get
            {
                if (ScanStageEnum >= OrganicScanStage.Log)
                    return false;

                if (Item.IsHidden)
                    return true;

                if (UnConfirmed && store.ExoViewSettings.FilterUnconfirmed)
                    return true;

                if (Value < store.ExoViewSettings.MinBioValue)
                    return true;
                return false;
            }
        }
        public bool NewSpecies => Item.IsNewSpecies;
        public string ColonyRange
        {
            get
            {
                var info = CheckInfo();

                if (info == null)
                    return string.Empty;

                return store.ExplorationViewSettings.DistanceUnit switch
                {
                    Distance.Miles => $"{info.ColonyRange * 3.280839895:N0} ft",
                    _ => $"{info.ColonyRange:N0} m",
                };
            }
        }

        private OrganicInfo? CheckInfo()
        {
            if (Item.Info is null || SpeciesEnglish == string.Empty)
                return null;

            return Item.Info;
        }
        public int AlternationIndex { get; set; }

        public bool IsHidden { get; set; }
        public void OnInfoUpdated()
        {
            if (Variants.Count == 0)
            {
                foreach (var variant in item.Variants)
                {
                    Variants.AddItem(new(variant, this));
                }
            }
            OnPropertyChanged(nameof(SystemName));
            OnPropertyChanged(nameof(ColonyRange));
            OnPropertyChanged(nameof(EstimatedValue));
            OnPropertyChanged(nameof(BodyName));
            OnPropertyChanged(nameof(ScanStage));
            OnPropertyChanged(nameof(EnglishName));
            OnPropertyChanged(nameof(ValueString));
            OnPropertyChanged(nameof(Value));
            OnPropertyChanged(nameof(Region));
            OnPropertyChanged(nameof(BonusString));
            OnPropertyChanged(nameof(Bonus));
            OnPropertyChanged(nameof(Info));
            OnPropertyChanged(nameof(UnConfirmed));
            OnPropertyChanged(nameof(GenusEnglish));
            OnPropertyChanged(nameof(SpeciesEnglish));
            OnPropertyChanged(nameof(CodexPage));
            OnPropertyChanged(nameof(ScanStageEnum));
            OnPropertyChanged(nameof(Variants));
            OnPropertyChanged(nameof(AlternationIndex));
            OnPropertyChanged(nameof(NewSpecies));
            OnPropertyChanged(nameof(WasLogged));
            OnPropertyChanged(nameof(Colour));
            Refresh();
            foreach (var variant in Variants)
            {
                variant.OnInfoUpdated();
            }
        }

        internal void Refresh()
        {
            OnPropertyChanged(nameof(ValueString));
            OnPropertyChanged(nameof(UnConfirmed));
            OnPropertyChanged(nameof(IsLessLikely));
            OnPropertyChanged(nameof(LessLikelyText));
            OnPropertyChanged(nameof(Filter));
        }
    }
}