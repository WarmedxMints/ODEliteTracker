using ODEliteTracker.Controls.Engineering;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Models.Ship;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Engineering;
using ODMVVM.Commands;
using ODMVVM.Helpers;
using ODMVVM.Helpers.ShipModules;
using ODMVVM.Services;
using ODMVVM.Services.MessageBox;
using ODMVVM.ViewModels;
using System.Windows;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels
{
    /// <summary>A figure in the ship editor.</summary>
    /// <param name="Change">From the ship as it was copied or imported, or empty for none.</param>
    /// <param name="IsBetter">True if there is no change.</param>
    public sealed record ShipStatVM(string Name, string Value, string Change, bool IsBetter, string Tip);

    /// <summary>A line of figures in the ship editor.</summary>
    public sealed record ShipStatGroupVM(ShipStatLines Line, IReadOnlyList<ShipStatVM> Stats)
    {
        public string Name { get; } = GetName(Line);
        /// <summary>Moving pips changes some of them.</summary>
        public bool UsesPips => Line is ShipStatLines.Speed or ShipStatLines.Handling or ShipStatLines.Weapons or ShipStatLines.Shields;

        internal static string GetName(ShipStatLines line) => line switch
        {
            ShipStatLines.Jump => Loc.Get("Jump"),
            ShipStatLines.Speed => Loc.Get("Speed"),
            ShipStatLines.Handling => Loc.Get("Handling"),
            ShipStatLines.Weapons => Loc.Get("Weapons"),
            ShipStatLines.Shields => Loc.Get("Shields"),
            ShipStatLines.Armour => Loc.Get("Armour"),
            ShipStatLines.Ship => Loc.Get("Ship"),
            _ => string.Empty,
        };
    }

    /// <summary>A line of figures to show or hide.</summary>
    public sealed class ShipStatLineVM(ShipStatLines line, Func<bool> get, Action<bool> set) : ODObservableObject
    {
        public ShipStatLines Line { get; } = line;
        public string Name { get; } = ShipStatGroupVM.GetName(line);

        public bool IsShown
        {
            get => get();
            set => set(value);
        }

        internal void Update() => OnPropertyChanged(nameof(IsShown));
    }

    /// <summary>The power a ship uses with its hardpoints retracted or deployed.</summary>
    /// <param name="Power">Megawatts for each priority, starting with 1.</param>
    /// <param name="Maximum">What the whole bar stands for.</param>
    /// <param name="Change">From the ship as it was copied or imported, or empty for none.</param>
    /// <param name="IsEnough">There is power for every priority.</param>
    public sealed record ShipPowerVM(string Name, IReadOnlyList<double> Power, double Output, double Maximum, string Value, string Change, bool IsBetter, bool IsEnough, string Tip);

    /// <summary>The ship editor tab. Its ships are copies, so nothing here changes the commander's own.</summary>
    public sealed class ShipEditorViewModel : ODObservableObject
    {
        private readonly EngineeringWishlistStore store;
        private readonly SharedDataStore sharedData;
        private readonly SettingsStore settings;
        private readonly ShortLinkService shortLinks;

        private static readonly NLog.Logger logger = NLog.LogManager.GetCurrentClassLogger();
        //Windows doesn't open longer ones
        private const int MaxOpenLink = 2000;

        private ShipDesigns designs = new();
        //Null until a commander's ships are loaded, so that the empty ones above are never saved over them
        private int? commanderId;
        private bool isReplacingChoices;
        private bool isUndoing;
        private IReadOnlyList<ShipDesignModuleVM> modules = [];
        private IReadOnlyList<ShipStatGroupVM> allStats = [];
        private bool isPeeking;

        /// <param name="addToWishlist">Starts a wishlist.</param>
        public ShipEditorViewModel(EngineeringWishlistStore store, SharedDataStore sharedData, SettingsStore settings, ShortLinkService shortLinks, Action<EngineeringWishlist> addToWishlist)
        {
            this.store = store;
            this.sharedData = sharedData;
            this.settings = settings;
            this.shortLinks = shortLinks;

            Pips = new(UpdateStats);
            StatLines = [.. Enum.GetValues<ShipStatLines>().Where(x => x != ShipStatLines.None).Select(x => new ShipStatLineVM(x, () => Settings.ShipStatLines.HasFlag(x), y => ShowLine(x, y)))];

            CopyShipCommand = new ODRelayCommand(_ => CopyShip(), _ => commanderId != null && SelectedOwnShip != null);
            NewShipCommand = new ODRelayCommand(_ => Add(ShipDesign.Create(SelectedHull!)), _ => commanderId != null && SelectedHull != null);
            ImportCommand = new ODRelayCommand(_ => ImportFromClipboard(), _ => commanderId != null);
            DuplicateCommand = new ODRelayCommand(_ => Duplicate(), _ => HasShip);
            ShareCommand = new ODRelayCommand(_ => Share(Selected?.GetShareCode()), _ => HasShip);
            CopyLinkCommand = new ODRelayCommand(_ => CopyLink(), _ => HasShip);
            CopyLongLinkCommand = new ODRelayCommand(_ => Share(Selected?.GetLink()), _ => HasShip);
            OpenLinkCommand = new ODRelayCommand(_ => OpenLink(), _ => HasShip);
            OpenShipyardCommand = new ODRelayCommand<ShipyardWebSite>(OpenShipyard, _ => HasShip);
            DeleteCommand = new ODRelayCommand(_ => AskDelete(), _ => HasShip);
            UndoAllCommand = new ODRelayCommand(_ => UndoAll(), _ => modules.Any(x => x.IsChanged));
            AddToWishlistCommand = new ODRelayCommand(_ => addToWishlist(CreateWishlist()), _ => Selected?.GetWishlistItems().Count > 0);
        }

        public ICommand CopyShipCommand { get; }
        public ICommand NewShipCommand { get; }
        public ICommand ImportCommand { get; }
        public ICommand DuplicateCommand { get; }
        public ICommand ShareCommand { get; }
        public ICommand CopyLinkCommand { get; }
        public ICommand CopyLongLinkCommand { get; }
        public ICommand OpenLinkCommand { get; }
        public ICommand OpenShipyardCommand { get; }
        public ICommand DeleteCommand { get; }
        public ICommand UndoAllCommand { get; }
        public ICommand AddToWishlistCommand { get; }

        public void Load(int commanderId)
        {
            this.commanderId = commanderId;
            ownShipId = null;
            designs = store.LoadDesigns(commanderId);

            //Ones saved before empty slots were included
            foreach (var ship in designs.Ships)
                ship.AddEmptySlots();

            OnShipSelected();
        }

        #region What to show
        private EngineeringViewSettings Settings => settings.EngineeringViewSettings;

        /// <summary>The rows for choosing a ship have a place of their own. False if they are hidden, or slide over the stats.</summary>
        public bool AreShipControlsPinned
        {
            //There is nothing else to do without a ship
            get => !HasShip || Settings.ShipControls == ShipControlsMode.Shown;
            set => SetShipControls(value ? ShipControlsMode.Shown : ShipControlsMode.Hidden);
        }

        public bool AutoHideShipControls
        {
            get => Settings.ShipControls == ShipControlsMode.AutoHide;
            set => SetShipControls(value ? ShipControlsMode.AutoHide : ShipControlsMode.Shown);
        }

        public bool AreShipControlsVisible => AreShipControlsPinned || IsPeeking;

        /// <summary>The mouse has opened the rows. Only if they hide on their own.</summary>
        public bool IsPeeking
        {
            get => isPeeking;
            set
            {
                isPeeking = value && AutoHideShipControls && HasShip;
                OnPropertyChanged(nameof(AreShipControlsVisible));
            }
        }

        /// <summary>The lines that can be shown, in order.</summary>
        public IReadOnlyList<ShipStatLineVM> StatLines { get; }

        public bool ShowStats
        {
            get => !Settings.HideShipStats;
            set
            {
                Settings.HideShipStats = !value;

                //Or the button would do nothing
                if (value && Settings.ShipStatLines == ShipStatLines.None)
                    Settings.ShipStatLines = EngineeringViewSettings.DefaultShipStatLines;

                UpdateShownStats();
            }
        }

        /// <summary>Only with figures that they change.</summary>
        public bool ShowPips => StatGroups.Any(x => x.UsesPips);

        private void SetShipControls(ShipControlsMode mode)
        {
            Settings.ShipControls = mode;
            isPeeking = false;
            UpdateShipControls();
        }

        private void UpdateShipControls()
        {
            OnPropertyChanged(nameof(AreShipControlsPinned));
            OnPropertyChanged(nameof(AutoHideShipControls));
            OnPropertyChanged(nameof(AreShipControlsVisible));
        }

        private void ShowLine(ShipStatLines line, bool isShown)
        {
            Settings.ShipStatLines = isShown ? Settings.ShipStatLines | line : Settings.ShipStatLines & ~line;

            //Choosing one is asking to see it
            if (isShown)
                Settings.HideShipStats = false;

            UpdateShownStats();
        }

        private void UpdateShownStats()
        {
            StatGroups = Settings.HideShipStats ? [] : [.. allStats.Where(x => Settings.ShipStatLines.HasFlag(x.Line))];
            OnPropertyChanged(nameof(StatGroups));
            OnPropertyChanged(nameof(ShowStats));
            OnPropertyChanged(nameof(ShowPips));

            foreach (var line in StatLines)
                line.Update();
        }
        #endregion

        #region Ships
        private ShipDesign? Selected => designs.Ships.ElementAtOrDefault(designs.Selected);
        public bool HasShip => Selected != null;

        /// <summary>The ships being edited.</summary>
        public IReadOnlyList<WishlistChoice> Ships { get; private set; } = [];

        public WishlistChoice? SelectedShip
        {
            get => isReplacingChoices ? null : Ships.ElementAtOrDefault(designs.Selected);
            set
            {
                //The combo box sends null while its ships change
                if (value == null || value.Index >= designs.Ships.Count || value.Index == designs.Selected)
                    return;

                designs.Selected = value.Index;
                Save();
                OnShipSelected();
            }
        }

        public string ShipName
        {
            get => Selected?.Name ?? string.Empty;
            set
            {
                var name = value?.Trim();

                if (Selected is { } ship && !string.IsNullOrEmpty(name) && name != ship.Name)
                {
                    ship.Name = name;
                    Save();
                }

                OnNamesChanged();
            }
        }

        public string ShipType => Selected is { } ship ? EliteHelpers.ConvertShipName(ship.Ship) : string.Empty;

        private void Add(ShipDesign design)
        {
            var name = design.Name.Length > 0 ? design.Name : EliteHelpers.ConvertShipName(design.Ship);
            design.Name = name;

            for (var i = 2; designs.Ships.Any(x => x.Name == design.Name); i++)
                design.Name = $"{name} {i}";

            designs.Ships.Add(design);
            designs.Selected = designs.Ships.Count - 1;
            Save();
            OnShipSelected();
        }

        private void Duplicate()
        {
            if (Selected is { } ship)
                Add(ship.Copy());
        }

        private void OpenShipyard(ShipyardWebSite site)
        {
            if (Selected is { } ship)
                ShipInfo.OpenShipyard(site, ship.GetLoadout(site), ship.Name);
        }

        /// <summary>What is on the share button.</summary>
        public string ShareText { get; private set; } = Loc.Get("Share");

        private bool isMakingLink;

        /// <summary>The short one if it can be made, or else the long one.</summary>
        private async Task<(string Link, bool IsShort)?> GetLink()
        {
            if (isMakingLink || Selected?.GetLink() is not { } link)
                return null;

            isMakingLink = true;
            SetShareText(Loc.Get("Making link"));

            try
            {
                var shorter = await shortLinks.CreateAsync(ShareLinkKind.Build, link[(link.IndexOf('#') + 1)..]);
                return (shorter ?? link, shorter != null);
            }
            finally
            {
                isMakingLink = false;
                SetShareText(Loc.Get("Share"));
            }
        }

        private async void CopyLink()
        {
            if (await GetLink() is not var (link, isShort))
                return;

            Share(link);

            if (!isShort)
                ShowShareMessage(Loc.Get("The server for short links can't be reached, so the long link was copied instead. It works in the same way."));
        }

        private async void Share(string? text)
        {
            if (text == null)
                return;

            if (!ODMVVM.Helpers.OperatingSystem.SetStringToClipboard(text))
            {
                ShowShareMessage(Loc.Get("Another program is using the clipboard. Please try again."));
                return;
            }

            SetShareText(Loc.Get("Copied"));
            await Task.Delay(2000);
            SetShareText(Loc.Get("Share"));
        }

        /// <summary>Shows the build's web page, as others will see it.</summary>
        private async void OpenLink()
        {
            if (await GetLink() is not var (link, _))
                return;

            if (link.Length > MaxOpenLink)
            {
                ShowShareMessage(Loc.Get("The link is too long for Windows to open. Use Copy Link, then paste it in your browser."));
                return;
            }

            try
            {
                ODMVVM.Helpers.OperatingSystem.OpenUrl(link);
            }
            catch (Exception ex)
            {
                logger.Warn(ex, "Failed to open a ship build link");
                ShowShareMessage(Loc.Get("The link could not be opened. Use Copy Link, then paste it in your browser."));
            }
        }

        private static void ShowShareMessage(string message) => ODDialogService.ShowWithOwner(Application.Current.MainWindow, Loc.Get("Share"), message);

        private void SetShareText(string text)
        {
            ShareText = text;
            OnPropertyChanged(nameof(ShareText));
        }

        private void AskDelete()
        {
            if (Selected is { } ship
                && ODDialogService.ShowWithOwner(Application.Current.MainWindow, Loc.Get("Delete Ship?"), Loc.Format($"Delete {ship.Name} from the ship editor?"), MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                Delete();
        }

        private void Delete()
        {
            designs.Ships.RemoveAt(designs.Selected);
            designs.Selected = Math.Clamp(designs.Selected, 0, Math.Max(0, designs.Ships.Count - 1));
            Save();
            OnShipSelected();
        }

        private void Save()
        {
            if (commanderId is { } id)
                store.SaveDesigns(id, designs);
        }

        private void OnNamesChanged()
        {
            ReplaceChoices(nameof(Ships), nameof(SelectedShip), () => Ships = [.. designs.Ships.Select((x, i) => new WishlistChoice(i, x.Name))]);
            OnPropertyChanged(nameof(ShipName));
        }

        //A combo box shows nothing if its selection isn't cleared before its choices are replaced
        private void ReplaceChoices(string choices, string selected, Action replace)
        {
            isReplacingChoices = true;
            OnPropertyChanged(selected);
            replace();
            OnPropertyChanged(choices);
            isReplacingChoices = false;
            OnPropertyChanged(selected);
        }
        #endregion

        #region Copy and import
        /// <summary>Every type of ship, to start a new one from.</summary>
        public IReadOnlyList<ShipHull> Hulls { get; } = [.. ShipHulls.All.OrderBy(x => x.Name)];

        private ShipHull? selectedHull;
        public ShipHull? SelectedHull
        {
            get => selectedHull;
            set => SetProperty(ref selectedHull, value);
        }

        /// <summary>The commander's own ships, to copy.</summary>
        public IReadOnlyList<WishlistShip> OwnShips { get; private set; } = [];

        private int? ownShipId;
        /// <summary>The one being flown until another is chosen.</summary>
        public WishlistShip? SelectedOwnShip
        {
            get => isReplacingChoices ? null : OwnShips.FirstOrDefault(x => x.Id == (ownShipId ?? sharedData.CurrentShipInfo?.ShipId)) ?? OwnShips.FirstOrDefault();
            set
            {
                //The combo box sends null while its ships change
                if (value == null || value == SelectedOwnShip)
                    return;

                ownShipId = value.Id;
                OnPropertyChanged();
            }
        }

        public void UpdateOwnShips(IEnumerable<WishlistShip> ships)
        {
            var updated = ships.Where(x => x.Id != null).ToList();

            if (updated.SequenceEqual(OwnShips))
                OnPropertyChanged(nameof(SelectedOwnShip));
            else
                ReplaceChoices(nameof(OwnShips), nameof(SelectedOwnShip), () => OwnShips = updated);
        }

        private void CopyShip()
        {
            if (SelectedOwnShip is { } choice && sharedData.Ships.FirstOrDefault(x => x.ShipId == choice.Id) is { } ship)
                Add(ShipDesign.Read(ship));
        }

        /// <summary>Shows a copy of one of the commander's ships, which is the last one made if it hasn't been changed.</summary>
        internal void Open(ShipInfo ship)
        {
            var design = ShipDesign.Read(ship);

            if (designs.Ships.FindIndex(x => x.IsSameBuild(design)) is >= 0 and var index)
            {
                designs.Selected = index;
                Save();
                OnShipSelected();
                return;
            }

            Add(design);
        }

        private async void ImportFromClipboard()
        {
            string? text = null;

            try
            {
                text = Clipboard.GetText();
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                //Another program has the clipboard open
            }

            var (full, error) = await shortLinks.ExpandAsync(text);

            //The commander was changed while it was fetched
            if (commanderId == null)
                return;

            if ((error ?? Import(full)) is { } message)
                ODDialogService.ShowWithOwner(Application.Current.MainWindow, Loc.Get("Import"), message);
        }

        /// <returns>Anything to tell the user, or null.</returns>
        internal string? Import(string? text)
        {
            if (ShipDesign.Read(text, out var error) is not { } design)
                return error;

            Add(design);
            return null;
        }
        #endregion

        #region Modules
        /// <summary>The slots by kind, and the power list.</summary>
        public IReadOnlyList<ShipCardVM> Cards { get; private set; } = [];
        public string Changes { get; private set; } = string.Empty;

        private void OnShipSelected()
        {
            var hull = ShipHulls.Get(Selected?.Ship);
            var slots = (Selected?.Modules ?? []).Select(x => (Module: x, Slot: ShipSlot.Parse(x.Slot)!))
                                                  .Where(x => x.Slot != null)
                                                  .OrderBy(x => x.Slot.Order)
                                                  .Select(x => (x.Slot, IsHatch: x.Module.Slot.Equals("CargoHatch", StringComparison.OrdinalIgnoreCase), Module: new ShipDesignModuleVM(x.Module, x.Slot, hull, OnModuleChanged)))
                                                  .ToList();

            modules = [.. slots.Select(x => x.Module)];

            //The cargo hatch can't be changed, so it is only in the power list
            Cards = [.. slots.Where(x => !x.IsHatch)
                             .GroupBy(x => x.Slot.Group, x => x.Module)
                             .OrderBy(x => x.Key)
                             .Select(x => new ShipDesignGroupVM(GetName(x.Key), GetPlaces(x.Key), [.. x])),
                     new ShipPowerCardVM(Loc.Get("Power"), [CardPanel.Bottom, CardPanel.Bottom])];

            OnNamesChanged();
            OnPropertyChanged(nameof(HasShip));
            OnPropertyChanged(nameof(ShipType));
            OnPropertyChanged(nameof(Cards));
            Pips.SetCrewSeats(hull?.Crew ?? 1);
            UpdateShipControls();
            UpdateChanges();
        }

        //What is on the outside of the ship, then the core, then the rest
        private static IReadOnlyList<int> GetPlaces(ShipSlotGroup group) => group switch
        {
            ShipSlotGroup.Hardpoints or ShipSlotGroup.Utility => [0, 0],
            ShipSlotGroup.Core => [1, 1],
            _ => [1, 2]
        };

        private static string GetName(ShipSlotGroup group) => group switch
        {
            ShipSlotGroup.Utility => Loc.Get("Utility mounts"),
            ShipSlotGroup.Core => Loc.Get("Core internals"),
            ShipSlotGroup.Optional => Loc.Get("Optional internals"),
            _ => group.ToString()
        };

        private void OnModuleChanged()
        {
            if (isUndoing)
                return;

            Save();
            UpdateChanges();
        }

        private void UndoAll()
        {
            //Saved once, not for every module
            isUndoing = true;

            foreach (var module in modules)
                module.Undo();

            isUndoing = false;
            OnModuleChanged();
        }

        private void UpdateChanges()
        {
            var count = modules.Count(x => x.IsChanged);
            Changes = count switch { 0 => Loc.Get("No changes"), 1 => Loc.Get("1 module changed"), _ => Loc.Format($"{count} modules changed") };
            OnPropertyChanged(nameof(Changes));
            UpdateStats();
            CommandManager.InvalidateRequerySuggested();
        }

        /// <summary>They stay as they are when another ship is chosen.</summary>
        public ShipPipsVM Pips { get; }
        /// <summary>The lines that are shown. Empty if the ship is newer than our data.</summary>
        public IReadOnlyList<ShipStatGroupVM> StatGroups { get; private set; } = [];
        /// <summary>Empty if the ship is newer than our data.</summary>
        public IReadOnlyList<ShipPowerVM> PowerBars { get; private set; } = [];
        /// <summary>Every module that uses power, including the cargo hatch. The ones that use the most are first.</summary>
        public IReadOnlyList<ShipDesignModuleVM> PowerModules { get; private set; } = [];
        /// <summary>The same, after a header for each column there could be.</summary>
        public IReadOnlyList<object> PowerRows => [.. Enumerable.Repeat(new ShipPowerHeaderVM(), 3), .. PowerModules];
        public bool HasPowerModules => PowerModules.Count > 0;
        public IReadOnlyList<string> Problems { get; private set; } = [];

        private void UpdateStats()
        {
            var ship = Selected;
            var pips = Pips.Pips;
            var stats = ship == null ? null : ShipDesignStats.Calculate(ship.Ship, ship.Modules, pips);
            var before = stats == null ? null : ShipDesignStats.Calculate(ship!.Ship, [.. ship.Modules.Select(x => x.AsFitted())], pips);

            var hull = ShipHulls.Get(ship?.Ship);

            allStats = stats == null || before == null || hull == null ? [] :
            [
                new(ShipStatLines.Jump,
                [
                    Create(Loc.Get("Max jump"), x => x.MaxJump, "0.00", " ly", true, Loc.Get("With no cargo, and only the fuel for one jump. The game lists this one")),
                    Create(Loc.Get("Unladen jump"), x => x.UnladenJump, "0.00", " ly", true, Loc.Get("With no cargo and a full tank")),
                    Create(Loc.Get("Laden jump"), x => x.LadenJump, "0.00", " ly", true, Loc.Get("With full cargo and a full tank")),
                    Create(Loc.Get("Unladen range"), x => x.UnladenRange, "N0", " ly", true, Loc.Get("How far one tank goes with no cargo")),
                    Create(Loc.Get("Laden range"), x => x.LadenRange, "N0", " ly", true, Loc.Get("How far one tank goes with full cargo")),
                ]),
                new(ShipStatLines.Speed,
                [
                    Create(Loc.Get("Speed"), x => x.Speed.Speed, "N0", " m/s", true, Loc.Format($"With {Describe(pips.Engines)} to ENG, a full tank and no cargo. With 4 it is {stats.Speed.TopSpeed:N0} m/s, which is what outfitting shows")),
                    Create(Loc.Get("Boost"), x => x.Speed.Boost, "N0", " m/s", true, Loc.Get("With a full tank and no cargo, the same as outfitting. Pips don't change it")),
                    Create(Loc.Get("Laden speed"), x => x.Speed.LadenSpeed, "N0", " m/s", true, Loc.Format($"With {Describe(pips.Engines)} to ENG, a full tank and full cargo")),
                    Create(Loc.Get("Laden boost"), x => x.Speed.LadenBoost, "N0", " m/s", true, Loc.Get("With a full tank and full cargo")),
                    CreateTime(Loc.Get("Boost every"), x => x.Speed.BoostInterval, "0.0", Loc.Format($"How often it can keep boosting with {Describe(pips.Engines)} to ENG")),
                ]),
                new(ShipStatLines.Handling,
                [
                    Create(Loc.Get("Pitch"), x => x.Speed.Pitch, "0.0", "\u00b0/s", true, Loc.Format($"How fast it turns up and down with {Describe(pips.Engines)} to ENG. With 4 it is {stats.Speed.TopPitch:0.0}\u00b0/s, which is what outfitting shows")),
                    Create(Loc.Get("Roll"), x => x.Speed.Roll, "0.0", "\u00b0/s", true, Loc.Get("With a full tank and no cargo. Pips don't change it")),
                    Create(Loc.Get("Yaw"), x => x.Speed.Yaw, "0.0", "\u00b0/s", true, hull.SlowestYaw < hull.Yaw ? Loc.Format($"How fast it turns left and right with {Describe(pips.Engines)} to ENG") : Loc.Get("How fast it turns left and right. Pips don't change it")),
                    CreateHeat(Loc.Get("Idle heat"), x => x.Heat.Idle, Loc.Get("With the hardpoints retracted and the thrusters idle")),
                    CreateHeat(Loc.Get("Moving heat"), x => x.Heat.Moving, Loc.Get("At full speed with the hardpoints retracted")),
                    CreateHeat(Loc.Get("Charging heat"), x => x.Heat.Charging, Loc.Get("At full speed with the frame shift drive charging. It takes a while to get this hot")),
                    .. stats.Heat.Firing == null ? Array.Empty<ShipStatVM>() : 
                    [
                        CreateHeat(Loc.Get("Firing heat"), x => x.Heat.Firing ?? x.Heat.Moving, Loc.Get("At full speed with every weapon firing and WEP kept full")),
                        CreateTime(Loc.Get("Overheats in"), x => x.Heat.Overheats, "0.0", Loc.Format($"How long every weapon can fire before the heat reaches 100%, at full speed with {Describe(pips.Weapons)} to WEP, starting with a full capacitor. Weapons make up to 5 times more heat as it empties. Cooling from Thermal Vent isn't included"), isMoreBetter: true)
                    ],
                ]),
                .. stats.Weapons is not { } weapons ? Array.Empty<ShipStatGroupVM>() : [new(ShipStatLines.Weapons,
                [
                    Create(Loc.Get("Damage"), x => x.Weapons?.Burst ?? 0, "0.0", "/s", true, weapons.Burst - weapons.Listed > 0.05
                                    ? Loc.Format($"With every weapon firing, until they reload. Outfitting shows {weapons.Listed:0.0}, as it leaves out weapons that can be charged. Here they aren't charged first")
                                    : Loc.Get("With every weapon firing, until they reload, the same as outfitting")),
                    Create(Loc.Get("Sustained"), x => x.Weapons?.Sustained ?? 0, "0.0", "/s", true, Loc.Get("Including the time to reload, with enough energy for all of them")),
                    .. weapons.Thargoid - weapons.Sustained < 0.05 ? Array.Empty<ShipStatVM>() :
                    [
                        Create(Loc.Get("Against Thargoids"), x => x.Weapons?.Thargoid ?? 0, "0.0", "/s", true, Loc.Get("Sustained damage to Thargoids, before their armour. Outfitting only counts 10% of what these weapons do just to them, and so do the other figures"))
                    ],
                    .. new[] { CreateDamage(Loc.Get("Absolute"), x => x.Absolute), CreateDamage(Loc.Get("Kinetic"), x => x.Kinetic), CreateDamage(Loc.Get("Thermal"), x => x.Thermal), CreateDamage(Loc.Get("Explosive"), x => x.Explosive), CreateDamage(Loc.Get("Caustic"), x => x.Caustic) }.OfType<ShipStatVM>(),
                    Create(Loc.Get("Piercing"), x => x.Weapons?.ArmourPiercing ?? 0, "N0", string.Empty, true, Loc.Get("The most armour piercing of any weapon. Those with less than the hardness of the other ship do less damage to it")),
                    CreateTime(Loc.Get("WEP lasts"), x => x.Weapons?.Lasts, "0.0", Loc.Format($"How long every weapon can fire with {Describe(pips.Weapons)} to WEP, starting with a full capacitor"), Loc.Get("Always"), true),
                    Create(Loc.Get("WEP supply"), x => x.Weapons?.Supplied ?? 0, "N0", "%", true, Loc.Format($"How much of the energy they use is supplied with {Describe(pips.Weapons)} to WEP. Once the capacitor is empty, they can only fire this much of the time")),
                ])],
                new(ShipStatLines.Shields,
                [
                    Create(Loc.Get("Strength"), x => x.Shields.Strength, "N0", " MJ", true, Loc.Get("Without any pips, the same as outfitting")),
                    Create(Loc.Format($"With pips ({stats.ShieldReduction:0.#}%)"), x => x.Shields.Strength / (1 - x.ShieldReduction / 100), "N0", " MJ", true, pips.Systems == 1
                                    ? Loc.Format($"How much damage they take if nothing resists it. {Describe(pips.Systems, true)} to SYS stops {stats.ShieldReduction:0.#}% of it")
                                    : Loc.Format($"How much damage they take if nothing resists it. {Describe(pips.Systems, true)} to SYS stop {stats.ShieldReduction:0.#}% of it")),
                    CreateDefence(Loc.Get("Kinetic"), x => x.Shields, x => x.Kinetic, " MJ", x => x.ShieldReduction),
                    CreateDefence(Loc.Get("Thermal"), x => x.Shields, x => x.Thermal, " MJ", x => x.ShieldReduction),
                    CreateDefence(Loc.Get("Explosive"), x => x.Shields, x => x.Explosive, " MJ", x => x.ShieldReduction),
                    CreateTime(Loc.Get("Rebuild"), x => x.ShieldRebuild, null, Loc.Format($"How long broken shields take to come back at half strength, with {Describe(pips.Systems)} to SYS and a full capacitor")),
                    CreateTime(Loc.Get("Recharge"), x => x.ShieldRecharge, null, Loc.Format($"How long they take to go from half to full strength, with {Describe(pips.Systems)} to SYS and a full capacitor")),
                    .. stats.ShieldCells > 0 ? [Create(Loc.Get("Shield cells"), x => x.ShieldCells, "N0", " MJ", true, Loc.Get("How much all of its shield cells add, if every one of them is used"))] : Array.Empty<ShipStatVM>(),
                ]),
                new(ShipStatLines.Armour,
                [
                    Create(Loc.Get("Strength"), x => x.Armour.Strength, "N0", string.Empty, true, Loc.Get("From the hull, its armour and any hull reinforcements")),
                    CreateDefence(Loc.Get("Kinetic"), x => x.Armour, x => x.Kinetic, string.Empty),
                    CreateDefence(Loc.Get("Thermal"), x => x.Armour, x => x.Thermal, string.Empty),
                    CreateDefence(Loc.Get("Explosive"), x => x.Armour, x => x.Explosive, string.Empty),
                    CreateDefence(Loc.Get("Caustic"), x => x.Armour, x => x.Caustic, string.Empty),
                    new(Loc.Get("Hardness"), hull.Hardness.ToString("N0"), string.Empty, true, Loc.Get("Weapons with less armour piercing than this do less damage. It is the same for every one of these ships")),
                    Create(Loc.Get("Module armour"), x => x.ModuleArmour, "N0", string.Empty, true, Loc.Get("How much damage its module reinforcements can take")),
                    Create(Loc.Get("Module protection"), x => x.ModuleProtection, "N0", "%", true, Loc.Get("How much of the damage to other modules goes to its module reinforcements instead")),
                ]),
                new(ShipStatLines.Ship,
                [
                    Create(Loc.Get("Cargo"), x => x.Cargo, "N0", " t", true, Loc.Get("All of its cargo racks")),
                    Create(Loc.Get("Fuel"), x => x.Fuel, "N0", " t", true, Loc.Get("All of its fuel tanks")),
                    Create(Loc.Get("Mass"), x => x.UnladenMass, "N1", " t", false, Loc.Get("With no fuel or cargo")),
                    Create(Loc.Get("Laden mass"), x => x.LadenMass, "N1", " t", false, Loc.Get("With full cargo and a full tank")),
                    new(Loc.Get("Mass lock"), hull.MassLock > 0 ? hull.MassLock.ToString("N0") : Loc.Get("Unknown"), string.Empty, true, Loc.Get("Ships with a higher number than yours slow down your frame shift drive when they are close")),
                    new(Loc.Get("Crew seats"), hull.Crew.ToString(), string.Empty, true, Loc.Get("Including yours")),
                    Create(Loc.Get("Cost"), x => x.Cost, "N0", " CR", false, Loc.Get("The full price of the ship and its modules. Pre-engineered and merc coin modules aren't included, as they aren't bought with credits")),
                ]),
            ];
            //Never longer than the plant can supply when it is enough, so the line shows what is spare
            var maximum = stats == null ? 0 : Math.Max(stats.PowerOutput, stats.PowerDeployed.Sum());
            PowerBars = stats == null || before == null ? [] :
            [
                CreatePower(Loc.Get("Retracted"), x => x.PowerRetracted),
                CreatePower(Loc.Get("Deployed"), x => x.PowerDeployed),
            ];
            Problems = ship == null ? [] : [.. ShipDesignStats.GetProblems(ship.Ship, ship.Modules)];
            UpdateShownStats();
            OnPropertyChanged(nameof(PowerBars));

            foreach (var module in modules)
                module.UpdatePower(stats);

            var powered = modules.Where(x => x.UsesPower).OrderByDescending(x => x.Power).ToList();

            //Replacing it would close a box that is being used
            if (!powered.SequenceEqual(PowerModules))
            {
                PowerModules = powered;
                OnPropertyChanged(nameof(PowerModules));
                OnPropertyChanged(nameof(PowerRows));
                OnPropertyChanged(nameof(HasPowerModules));
            }

            OnPropertyChanged(nameof(Problems));

            ShipStatVM Create(string name, Func<ShipDesignStats, double> get, string format, string unit, bool isMoreBetter, string tip)
            {
                var (text, isBetter) = GetChange(get(stats) - get(before), format, isMoreBetter);
                return new(name, get(stats).ToString(format) + unit, text, isBetter, tip);
            }

            //The name has the resistance, as the strength is what matters
            ShipStatVM CreateDefence(string type, Func<ShipDesignStats, ShipDefence> get, Func<ShipDefence, double> getResistance, string unit, Func<ShipDesignStats, double>? getReduction = null)
            {
                var resistance = getResistance(get(stats));
                return Create($"{type} ({resistance.ToString("0.#")}%)", x => get(x).GetStrength(getResistance(get(x))) / (1 - (getReduction?.Invoke(x) ?? 0) / 100), "N0", unit, true,
                              (resistance < 0 ? Loc.Format($"How much {type.ToLower()} damage it takes. It takes {-resistance:0.#}% more than it is hit with") : Loc.Format($"How much {type.ToLower()} damage it takes. It resists {resistance:0.#}%"))
                              + (getReduction == null ? string.Empty : Loc.Get(", and the pips to SYS stop more")));
            }

            ShipStatVM CreateHeat(string name, Func<ShipDesignStats, double> get, string tip)
            {
                var stat = Create(name, get, "N0", "%", false, Loc.Format($"{tip}. This is what the heat gauge settles at"));
                return get(stats) >= ShipHeat.TooHot ? stat with { Value = Loc.Get("Overheats"), Tip = Loc.Format($"{tip}. It makes more heat than it can get rid of") } : stat;
            }

            //Null if there is none of it
            ShipStatVM? CreateDamage(string type, Func<ShipDamageTypes, double> get) =>
                get(stats.Weapons!.Types) is var share && share < 0.5 ? null
                : Create($"{type} ({share:0}%)", x => x.Weapons is { } weapons ? weapons.Sustained * get(weapons.Types) / 100 : 0, "0.0", "/s", true, Loc.Format($"How much of the sustained damage is {type.ToLower()}"));

            static string Describe(double pips, bool isStart = false) => pips switch { 0 => isStart ? Loc.Get("No pips") : Loc.Get("no pips"), 1 => Loc.Get("1 pip"), _ => Loc.Format($"{pips:0.#} pips") };

            //Null is never
            ShipStatVM CreateTime(string name, Func<ShipDesignStats, double?> get, string? format, string tip, string? never = null, bool isMoreBetter = false)
            {
                var (now, then) = (get(stats), get(before));
                var (text, isBetter) = now is { } x && then is { } y ? GetChange(Math.Round(x, format == null ? 0 : 1) - Math.Round(y, format == null ? 0 : 1), format ?? "0", isMoreBetter) : (string.Empty, true);
                return new(name, now is not { } time ? never ?? Loc.Get("Never") : format != null && time < 60 ? $"{time.ToString(format)} s" : $"{(int)time / 60}:{(int)time % 60:00}{(time == ShipWeapons.LongestTime ? "+" : string.Empty)}", text.Length > 0 ? $"{text} s" : text, isBetter, tip);
            }

            ShipPowerVM CreatePower(string name, Func<ShipDesignStats, IReadOnlyList<double>> get)
            {
                var power = get(stats);
                var tip = new List<string> { Loc.Format($"Power used with the hardpoints {name.ToLower()}. Green keeps running if the power plant has no health left, orange doesn't, and red doesn't have enough power"), Loc.Get("The white line is what the power plant supplies. The faint lines are the 50% that it supplies with no health left, and the 40% that drops to when it malfunctions") };
                var used = 0d;

                for (var i = 0; i < power.Count; i++)
                {
                    used += power[i];

                    if (power[i] > 0)
                        tip.Add(Loc.Format($"Priority {i + 1}: {power[i]:0.00} MW") + ShipDesignStats.GetPowerState(used, stats.PowerOutput) switch { PowerState.NotEnough => Loc.Get(", not enough power"), PowerState.Protected => Loc.Get(", keeps running"), _ => string.Empty });
                }

                var (text, isBetter) = GetChange(used - get(before).Sum(), "0.00", false);
                return new(name, power, stats.PowerOutput, maximum, Loc.Format($"{used:0.00} of {stats.PowerOutput:0.00} MW"), text, isBetter, ShipDesignStats.GetPowerState(used, stats.PowerOutput) != PowerState.NotEnough, string.Join(Environment.NewLine, tip));
            }

            static (string Text, bool IsBetter) GetChange(double change, string format, bool isMoreBetter)
            {
                var text = change.ToString(format);
                //It can be too small to show
                return text.Any(x => x is >= '1' and <= '9') ? ((change > 0 ? "+" : string.Empty) + text, change > 0 == isMoreBetter) : (string.Empty, true);
            }
        }

        internal EngineeringWishlist CreateWishlist()
        {
            var ship = Selected!;
            //It may have been sold since
            var isOwned = sharedData.Ships.Any(x => x.ShipId == ship.ShipId);
            return new() { Name = ship.Name, Items = ship.GetWishlistItems(), ShipId = isOwned ? ship.ShipId : null };
        }
        #endregion
    }
}
