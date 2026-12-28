using EliteJournalReader;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODExobiology;
using ODExobiology.Horizons;
using ODMVVM.Commands;
using ODMVVM.Helpers;
using ODMVVM.ViewModels;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Exploration
{
    /// <summary>Every species and what it needs to grow, taken from the same rules as the predictions</summary>
    public sealed class ExoCodexVM : ODObservableObject, IDisposable
    {
        private readonly SettingsStore settingsStore;
        private readonly List<ExoCodexSpeciesVM> species = [];

        public ExoCodexVM(ExplorationCodexStore codexStore, SettingsStore settingsStore, BioFindsVM finds)
        {
            this.settingsStore = settingsStore;
            Finds = finds;

            foreach (var genus in ExoData.AllGenus)
            {
                codexStore.OrganicScanItems.TryGetValue(genus.Codex, out var items);

                foreach (var item in genus.Species)
                    species.Add(new(genus, item, items?.FirstOrDefault(x => x.SpeciesCodex == item.SpeciesCodex)));
            }

            species.Sort((x, y) =>
            {
                var order = string.Compare(x.Genus, y.Genus, StringComparison.Ordinal);
                return order != 0 ? order : string.Compare(x.Name, y.Name, StringComparison.Ordinal);
            });

            SpeciesView = new ListCollectionView(species) { Filter = x => x is ExoCodexSpeciesVM item && IsMatch(item) };
            SpeciesView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ExoCodexSpeciesVM.Genus)));
            ClearSearchCommand = new ODRelayCommand(_ => SearchText = string.Empty);
            OpenBioforgeCommand = new ODRelayCommand<string>(OpenBioforge);
            Selected = species.FirstOrDefault();
        }

        public void Dispose() => Finds.Dispose();

        public ICollectionView SpeciesView { get; }
        public BioFindsVM Finds { get; }
        public ICommand ClearSearchCommand { get; }
        public ICommand OpenBioforgeCommand { get; }
        public string OpenBioforgeText { get; } = Loc.Format($"Open on {"Bioforge"}");

        private string searchText = string.Empty;
        public string SearchText
        {
            get => searchText;
            set
            {
                if (searchText == value)
                    return;
                searchText = value;
                OnPropertyChanged(nameof(SearchText));
                OnPropertyChanged(nameof(IsSearching));
                SpeciesView.Refresh();
                OnPropertyChanged(nameof(NothingFound));
            }
        }
        public bool IsSearching => searchText.Length > 0;
        public bool NothingFound => SpeciesView.IsEmpty;

        private ExoCodexSpeciesVM? selected;
        public ExoCodexSpeciesVM? Selected
        {
            get => selected;
            set
            {
                //The list clears it when a search hides it, which should leave the page open
                if (value is null || selected == value)
                    return;
                selected = value;
                Page = new(value, settingsStore.ExplorationViewSettings);
                Finds.SetSpecies(value.Species);
                OnPropertyChanged(nameof(Selected));
                OnPropertyChanged(nameof(Page));
            }
        }

        public ExoCodexPage? Page { get; private set; }

        /// <param name="codex">A species, or a genus to go to its first one</param>
        public bool Open(string? codex)
        {
            if (string.IsNullOrEmpty(codex))
                return false;

            var found = species.FirstOrDefault(x => x.Species.SpeciesCodex == codex) ?? species.FirstOrDefault(x => x.GenusCodex == codex);

            if (found is null)
                return false;

            SearchText = string.Empty;
            Selected = found;
            return true;
        }

        /// <summary>For something found, or a change of units</summary>
        public void Refresh()
        {
            foreach (var item in species)
                item.Refresh();

            if (selected is null)
                return;
            Page = new(selected, settingsStore.ExplorationViewSettings);
            OnPropertyChanged(nameof(Page));
        }

        private void OpenBioforge(string? name)
        {
            if (string.IsNullOrEmpty(name) == false)
                WebsiteService.OpenBioforge(name);
        }

        private bool IsMatch(ExoCodexSpeciesVM item) =>
            searchText.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(x => item.SearchName.Contains(x, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A species in the codex's list</summary>
    public sealed class ExoCodexSpeciesVM(GenusBase genus, SpeciesBase species, OrganicChecklistItem? found) : ODObservableObject
    {
        public SpeciesBase Species { get; } = species;
        public string GenusCodex { get; } = genus.Codex;
        public string Genus { get; } = genus.Genus;
        public string Name { get; } = species.ShortName;
        public string FullName { get; } = species.FullName;
        public string SearchName { get; } = $"{genus.Genus} {species.SpeciesName}";
        public OrganicChecklistItem? Found { get; } = found;
        public bool IsFound => State >= OrganicScanState.Marked;
        public string StateText => IsFound ? State.GetText() : string.Empty;

        /// <summary>The best of any region</summary>
        private OrganicScanState State => Found is null ? OrganicScanState.None : Found.Region.Values.DefaultIfEmpty().Max();

        internal void Refresh()
        {
            OnPropertyChanged(nameof(IsFound));
            OnPropertyChanged(nameof(StateText));
        }
    }

    public sealed record ExoCodexFact(string Name, string Value);

    /// <summary>One set of conditions the species grows in</summary>
    public sealed record ExoCodexCondition(string Atmosphere, string Temperature, string Pressure, string Other);

    public sealed record ExoCodexVariant(string Name, string FullName, string Needs, string State, bool IsFound);

    /// <summary>Everything about the chosen species</summary>
    public sealed class ExoCodexPage
    {
        private const double PascalsPerAtmosphere = 101_325;

        private readonly ExplorationViewSettings units;

        public ExoCodexPage(ExoCodexSpeciesVM item, ExplorationViewSettings units)
        {
            this.units = units;
            var species = item.Species;
            var info = OrganicValues.GetOrganicInfo(species.SpeciesCodex, species.SpeciesName, DateTime.UtcNow);

            Name = item.FullName;
            StateText = item.StateText;
            Facts = [.. GetFacts(species, info)];
            Conditions = [.. species.Limits.Select(x => GetCondition(species, x))];
            Variants = species.Variants.Count == 1 && species.Variants[0].Colour == VariantColours.Unknown
                ? []
                : [.. species.Variants.Select(x => GetVariant(species, x, item.Found)).OrderBy(x => x.Name, StringComparer.Ordinal)];

            Regions = [.. species.Regions];
            var isEveryRegion = Regions.Count >= Enum.GetValues<GalacticRegions>().Length - 1;
            RegionsTitle = isEveryRegion ? Loc.Get("Found in every region")
                         : Regions.Count == 1 ? Loc.Get("Found in one region")
                         : Loc.Format($"Found in {Regions.Count:N0} regions");
            RegionNames = isEveryRegion ? null : Join(Regions.Select(x => x.GetText()).Order());
            FoundRegionNames = item.Found is null ? null : Join(item.Found.Region.Where(x => x.Key != GalacticRegions.Unknown && x.Value >= OrganicScanState.Marked).Select(x => x.Key.GetText()).Order());
        }

        public string Name { get; }
        public string StateText { get; }
        public IReadOnlyList<ExoCodexFact> Facts { get; }
        public IReadOnlyList<ExoCodexCondition> Conditions { get; }
        public IReadOnlyList<ExoCodexVariant> Variants { get; }
        public bool HasVariants => Variants.Count > 0;
        public List<GalacticRegions> Regions { get; }
        public string RegionsTitle { get; }
        public string? RegionNames { get; }
        /// <summary>The regions the commander has found it in, or null if there are none</summary>
        public string? FoundRegionNames { get; }

        private IEnumerable<ExoCodexFact> GetFacts(SpeciesBase species, OrganicInfo info)
        {
            yield return new(Loc.Get("Value"), $"{info.Value:N0}");
            yield return new(Loc.Get("First Logged"), $"{info.Value * 5L:N0}");
            yield return new(Loc.Get("Sample Distance"), units.DistanceUnit == Distance.Miles ? $"{info.ColonyRange * 3.280839895:N0} ft" : $"{info.ColonyRange:N0} m");
            yield return new(Loc.Get("Planets"), species.Planets.Count == 0 ? Loc.Get("Any") : Join(species.Planets.Select(x => x.GetText()))!);
            yield return new(Loc.Get("Gravity"), GetRange(species.MinGravity, GetLimit(species.MaxGravity), x => $"{x:0.###} g"));
            yield return new(Loc.Get("Volcanism"), GetVolcanism(species));

            if (species.MinDistance > 0)
                yield return new(Loc.Get("Distance"), GetRange(species.MinDistance, GetLimit(species.MaxDistance), x => $"{x:N0} ls"));
            if (species.LitByStars.Count > 0)
                yield return new(Loc.Get("Lit By"), Join(species.LitByStars.Select(x => x.GetText()))!);
            if (species.SystemStars.Count > 0)
                yield return new(Loc.Get("Star In The System"), Join(species.SystemStars.Select(GetStar))!);
            if (species.SystemPlanets.Count > 0)
                yield return new(Loc.Get("Planet In The System"), Join(species.SystemPlanets.Select(x => x.GetText()))!);
            if (species.Areas.Count > 0)
                yield return new(Loc.Get("Area"), Loc.Get("Only in parts of its regions"));
            if (species.NeedsNebula)
                yield return new(Loc.Get("Nebula"), Loc.Get("In or near one"));
            if (species.OnlySystem is not null)
                yield return new(Loc.Get("System"), Loc.Format($"Only found in {species.OnlySystem}"));
        }

        private ExoCodexCondition GetCondition(SpeciesBase species, SpawnLimits limits)
        {
            var other = new List<string>();

            if (limits.Planets.Count > 0)
                other.Add(Join(limits.Planets.Select(x => x.GetText()))!);
            if (limits.Gas is not null)
                other.Add(Loc.Format($"At least {limits.MinPercent:0.##} % {GetAtmosphere(limits.Gas)}"));
            if (limits.MinGravity > 0)
                other.Add(GetRange(limits.MinGravity, 0, x => $"{x:0.###} g"));
            if (limits.Volcanic is not null)
                other.Add(limits.Volcanic.Value ? Loc.Get("With volcanism") : Loc.Get("No volcanism"));

            return new(GetAtmospheres(species, limits),
                       GetRange(limits.MinTemperature, limits.MaxTemperature, GetTemperature),
                       species.NoAtmosphere || species is HorizonsSpecies ? string.Empty : GetRange(limits.MinPressure, limits.MaxPressure, GetPressure),
                       string.Join('\n', other));
        }

        private static string GetAtmospheres(SpeciesBase species, SpawnLimits limits)
        {
            if (species.NoAtmosphere)
                return Loc.Get("No atmosphere");
            if (species is HorizonsSpecies)
                return Loc.Get("Mostly none, sometimes a thin one");
            if (limits.Atmospheres.Count == 0)
                return Loc.Get("Any thin atmosphere");

            //They can only be landed on if it is thin, and both spellings of sulphur are listed
            return Join(limits.Atmospheres.Select(x => x.ToString())
                                          .Where(x => x.StartsWith("thin_"))
                                          .Select(x => GetAtmosphere(x["thin_".Length..].Replace("_atmosphere", string.Empty)))
                                          .Distinct())!;
        }

        private static string GetAtmosphere(string name)
        {
            name = name.Replace("_", string.Empty).Replace("sulfur", "sulphur");
            return Enum.TryParse<AtmosphereClass>(name, true, out var atmosphere) ? atmosphere.GetText() : name;
        }

        private static string GetStar(StarNeed star) => star.LuminosityClasses.Length == 0
            ? star.Type.GetText()
            : $"{star.Type.GetText()} ({string.Join(", ", star.LuminosityClasses)})";

        private static string GetVolcanism(SpeciesBase species)
        {
            var all = Enum.GetValues<Volcanism>().Where(x => x != Volcanism.None).ToList();
            var allowed = all.Where(species.AllowsVolcanism).ToList();
            var isOptional = species.AllowsVolcanism(Volcanism.None);

            if (allowed.Count == all.Count)
                return isOptional ? Loc.Get("Makes no difference") : Loc.Get("Any");

            static bool IsMinor(Volcanism x) => x.ToString().StartsWith("minor_");
            static bool IsMajor(Volcanism x) => x.ToString().StartsWith("major_");

            if (allowed.SequenceEqual(all.Where(IsMajor)))
                return Loc.Get("Any major");
            if (allowed.SequenceEqual(all.Where(x => !IsMajor(x))))
                return Loc.Get("Any except major");
            if (allowed.SequenceEqual(all.Where(x => !IsMinor(x))))
                return Loc.Get("Any except minor");

            //One name for a kind when every strength of it will do
            var names = new List<string>();
            foreach (var kind in allowed.GroupBy(x => x.ToString().Replace("minor_", string.Empty).Replace("major_", string.Empty)))
            {
                var plain = kind.FirstOrDefault(x => !IsMinor(x) && !IsMajor(x));

                if (plain != Volcanism.None && kind.Count() == all.Count(x => x.ToString().EndsWith(kind.Key)))
                    names.Add(plain.GetText());
                else
                    names.AddRange(kind.Select(x => x.GetText()));
            }

            if (isOptional)
                names.Insert(0, Volcanism.None.GetText());
            return Join(names)!;
        }

        private static ExoCodexVariant GetVariant(SpeciesBase species, Variant variant, OrganicChecklistItem? found)
        {
            var needs = new List<string>();

            //With only one colour, any of the stars it is lit by will do
            if (species.Variants.Count == 1 && species.LitByStars.Count > 0)
                needs.AddRange(species.LitByStars.Select(x => x.GetText()));
            else if (variant.StarType != StarType.Unknown)
                needs.Add(variant.StarType.GetText());
            if (variant.StarType2 != StarType.Unknown)
                needs.Add(variant.StarType2.GetText());
            if (variant.Material != PlanetMaterial.None)
                needs.Add(variant.Material.GetText());

            var state = found?.Variants.Values.SelectMany(x => x).Where(x => x.VariantCodex == variant.Codex).Select(x => x.State).DefaultIfEmpty().Max() ?? OrganicScanState.None;
            var isFound = state >= OrganicScanState.Marked;

            return new(variant.Colour.ToString(), $"{species.FullName} - {variant.Colour}", string.Join(", ", needs), isFound ? state.GetText() : string.Empty, isFound);
        }

        /// <param name="max">0 for no limit</param>
        private static string GetRange(double min, double max, Func<double, string> format) => (min > 0, max > 0) switch
        {
            (true, true) => Loc.Format($"{format(min)} to {format(max)}"),
            (true, false) => Loc.Format($"At least {format(min)}"),
            (false, true) => Loc.Format($"Up to {format(max)}"),
            _ => Loc.Get("Any"),
        };

        private static double GetLimit(double value) => value == double.MaxValue ? 0 : value;

        private static string? Join(IEnumerable<string> names) => string.Join(", ", names) is { Length: > 0 } text ? text : null;

        private string GetTemperature(double kelvin) => units.TemperatureDisplay switch
        {
            Temperature.Celsius => $"{kelvin - 273.15:N0} °C",
            Temperature.Fahrenheit => $"{((kelvin - 273.15) * 9 / 5) + 32:N0} °F",
            _ => $"{kelvin:N0} K",
        };

        private string GetPressure(double atmospheres) => units.PressureUnit switch
        {
            Pressure.Atmosphere => $"{atmospheres:0.####} atm",
            Pressure.Psi => $"{atmospheres * PascalsPerAtmosphere / 6894.757:0.###} psi",
            _ => $"{atmospheres * PascalsPerAtmosphere:N0} Pa",
        };
    }
}
