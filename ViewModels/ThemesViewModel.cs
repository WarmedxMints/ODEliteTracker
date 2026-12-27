using ODEliteTracker.Localisation;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.Themes;
using ODEliteTracker.ViewModels.ModelViews;
using ODMVVM.Commands;
using ODMVVM.Services.MessageBox;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ODEliteTracker.ViewModels
{
    /// <summary>Where users make their own themes. It is opened from the settings.</summary>
    public sealed class ThemesViewModel : ODViewModel
    {
        public const int MaxNameLength = 40;
        /// <summary>Anything less than this is hard to read. The web's guidelines have the same limit for large text.</summary>
        private const double LeastContrast = 3;

        public ThemesViewModel(SettingsStore settings, ThemeManager themeManager, NavigationService navigationService)
        {
            this.settings = settings;
            this.themeManager = themeManager;
            this.navigationService = navigationService;

            Swatches = ThemeSwatchVM.CreateAll();
            SwatchView = CollectionViewSource.GetDefaultView(Swatches);
            SwatchView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ThemeSwatchVM.Group)));
            selectedSwatch = Swatches[0];

            // Changing the whole app takes a moment, so not for every movement of the mouse
            applyTimer = new(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(50) };
            applyTimer.Tick += (_, _) => ApplyNow();

            foreach (var theme in settings.GetThemes())
                Themes.Add(new(theme));
            selectedTheme = Themes.First(x => x.Choice == settings.GetCurrentTheme());
            palette = original = selectedTheme.Choice.Palette;

            CopyCommand = new ODRelayCommand((_) => AddTheme(palette, IsCustom ? ThemeName : $"My {ThemeName}"));
            DeleteCommand = new ODRelayCommand(OnDelete, (_) => IsCustom);
            UndoCommand = new ODRelayCommand((_) => SetPalette(original), (_) => IsCustom && !palette.IsSameAs(original));
            CopyCodeCommand = new ODRelayCommand(OnCopyCode);
            ImportCommand = new ODRelayCommand(OnImport, (_) => !string.IsNullOrWhiteSpace(ImportText));
            CloseCommand = new ODRelayCommand((_) => navigationService.NavigateTo<SettingsViewModel>());

            ShowPalette();
        }

        private readonly SettingsStore settings;
        private readonly ThemeManager themeManager;
        private readonly NavigationService navigationService;
        private readonly DispatcherTimer applyTimer;

        /// <summary>The colours as they are now, which the app may be a moment behind.</summary>
        private ThemePalette palette;
        /// <summary>As they were when the theme was picked.</summary>
        private ThemePalette original;

        public override bool IsLive => true;

        public override string ToString() => Loc.Get("Themes");

        public ICommand CopyCommand { get; }
        public ICommand DeleteCommand { get; }
        public ICommand UndoCommand { get; }
        public ICommand CopyCodeCommand { get; }
        public ICommand ImportCommand { get; }
        public ICommand CloseCommand { get; }

        #region Themes
        public ObservableCollection<ThemeItemVM> Themes { get; } = [];

        private ThemeItemVM selectedTheme;
        public ThemeItemVM SelectedTheme
        {
            get => selectedTheme;
            set
            {
                if (value is null || value == selectedTheme)
                    return;

                selectedTheme = value;
                palette = original = value.Choice.Palette;
                applyTimer.Stop();
                settings.UseTheme(value.Choice);
                ShowPalette();
                Status = string.Empty;
                OnPropertyChanged(nameof(SelectedTheme));
                OnPropertyChanged(nameof(IsCustom));
                OnPropertyChanged(nameof(ThemeName));
            }
        }

        public bool IsCustom => selectedTheme.IsCustom;

        public string ThemeName
        {
            get => selectedTheme.Name;
            set
            {
                var name = value.Trim();
                if (selectedTheme.Choice.Custom is { } custom && name.Length > 0 && name != custom.Name)
                {
                    custom.Name = GetFreeName(name);
                    selectedTheme.Update();
                    themeManager.OnThemesChanged();
                }
                OnPropertyChanged(nameof(ThemeName));
            }
        }

        private void AddTheme(ThemePalette colours, string name)
        {
            var theme = new CustomTheme { Name = GetFreeName(name), Colours = colours.ToString() };
            settings.CustomThemes.Themes.Add(theme);
            var item = new ThemeItemVM(new(theme.Name, Theme.OD, theme));
            Themes.Add(item);
            SelectedTheme = item;
        }

        private string GetFreeName(string name)
        {
            bool IsFree(string x) => !settings.GetThemes().Any(y => string.Equals(x, y.Name, StringComparison.OrdinalIgnoreCase));

            name = name.Trim();
            if (name.Length > MaxNameLength)
                name = name[..MaxNameLength].Trim();
            if (name.Length == 0)
                name = "My theme";
            if (IsFree(name))
                return name;

            // Copies of "My theme 2" should be 3 and not "2 2"
            var start = name.TrimEnd([.. "0123456789"]).TrimEnd();
            if (start.Length == 0)
                start = name;
            for (var i = 2; ; i++)
            {
                if (IsFree($"{start} {i}"))
                    return $"{start} {i}";
            }
        }

        private void OnDelete(object? _)
        {
            if (selectedTheme.Choice.Custom is not { } custom
                || ODDialogService.ShowWithOwner(null, Loc.Get("Delete Theme"), Loc.Format($"Delete {custom.Name}? It can't be brought back."), MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;

            Delete(custom);
        }

        private void Delete(CustomTheme custom)
        {
            var item = selectedTheme;
            settings.CustomThemes.Themes.Remove(custom);
            // The one above, which is always there as the built in ones come first
            SelectedTheme = Themes[Themes.IndexOf(item) - 1];
            Themes.Remove(item);
        }
        #endregion

        #region Colours
        private readonly IReadOnlyList<ThemeSwatchVM> Swatches;
        public ICollectionView SwatchView { get; }

        private ThemeSwatchVM selectedSwatch;
        public ThemeSwatchVM SelectedSwatch
        {
            get => selectedSwatch;
            set
            {
                if (value is null || value == selectedSwatch)
                    return;
                selectedSwatch = value;
                OnPropertyChanged(nameof(SelectedSwatch));
                OnPropertyChanged(nameof(SelectedColour));
            }
        }

        public Color SelectedColour
        {
            get => selectedSwatch.Value;
            set
            {
                if (IsCustom && value != selectedSwatch.Value)
                    SetPalette(palette.With(selectedSwatch.Colour, value));
            }
        }

        private void SetPalette(ThemePalette value)
        {
            if (selectedTheme.Choice.Custom is not { } custom)
                return;

            palette = value;
            custom.Colours = value.ToString();
            ShowPalette();
            if (!applyTimer.IsEnabled)
                applyTimer.Start();
        }

        private void ApplyNow()
        {
            applyTimer.Stop();
            themeManager.SetPalette(palette);
            selectedTheme.Update();
        }

        private void ShowPalette()
        {
            foreach (var swatch in Swatches)
            {
                if (swatch.Value != palette[swatch.Colour])
                    swatch.Value = palette[swatch.Colour];
            }
            Warnings = GetWarnings(palette);
            OnPropertyChanged(nameof(SelectedColour));
            OnPropertyChanged(nameof(Warnings));
        }

        /// <summary>What would be hard to read.</summary>
        public IReadOnlyList<string> Warnings { get; private set; } = [];

        public static IReadOnlyList<string> GetWarnings(ThemePalette palette)
        {
            (ThemeColour Front, ThemeColour Back, string Text)[] pairs =
            [
                (ThemeColour.Text, ThemeColour.Panels, Loc.Get("Text on panels")),
                (ThemeColour.Text, ThemeColour.Window, Loc.Get("Text on the window")),
                (ThemeColour.Text, ThemeColour.AlternateRows, Loc.Get("Text on alternate rows")),
                (ThemeColour.Text, ThemeColour.TextBoxes, Loc.Get("Text in text boxes")),
                (ThemeColour.Text, ThemeColour.Bars, Loc.Get("Text on the bars")),
                (ThemeColour.Headings, ThemeColour.Panels, Loc.Get("Headings on panels")),
                (ThemeColour.Headings, ThemeColour.Window, Loc.Get("Headings on the window")),
                (ThemeColour.ButtonText, ThemeColour.Buttons, Loc.Get("Button text")),
                (ThemeColour.ButtonText, ThemeColour.NavigationButtons, Loc.Get("Icons on the navigation buttons")),
            ];
            return [.. pairs.Where(x => ColourMaths.GetContrast(palette[x.Front], palette[x.Back]) < LeastContrast).Select(x => x.Text)];
        }
        #endregion

        #region Sharing
        private string importText = string.Empty;
        public string ImportText
        {
            get => importText;
            set
            {
                importText = value;
                OnPropertyChanged(nameof(ImportText));
            }
        }

        private string status = string.Empty;
        public string Status
        {
            get => status;
            private set
            {
                status = value;
                OnPropertyChanged(nameof(Status));
            }
        }

        private void OnCopyCode(object? _) => Status = ODMVVM.Helpers.OperatingSystem.SetStringToClipboard(palette.GetCode(ThemeName))
            ? Loc.Get("Copied. Send it to a friend, who can paste it below in their own app.")
            : Loc.Get("Something else is using the clipboard. Try again.");

        private void OnImport(object? _)
        {
            if (ThemePalette.FindCode(ImportText) is not { } found)
            {
                Status = Loc.Get("There is no theme code in that.");
                return;
            }

            ImportText = string.Empty;
            AddTheme(found.Palette, found.Name);
            Status = Loc.Format($"Added {ThemeName}.");
        }
        #endregion

        public override void Dispose()
        {
            if (applyTimer.IsEnabled)
                ApplyNow();
            settings.SaveSettings();
        }
    }
}
