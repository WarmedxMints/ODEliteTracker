using ODEliteTracker.Localisation;
using ODEliteTracker.Themes;
using ODMVVM.ViewModels;
using System.Globalization;
using System.Windows.Media;

namespace ODEliteTracker.ViewModels.ModelViews
{
    /// <summary>One theme in the list.</summary>
    public sealed class ThemeItemVM(ThemeChoice choice) : ODObservableObject
    {
        public ThemeChoice Choice { get; private set; } = choice;
        public string Name => Choice.ToString();
        public bool IsCustom => Choice.Custom != null;
        public string Kind => IsCustom ? Loc.Get("Yours") : Loc.Get("Built in");

        /// <summary>A few of its colours, to tell it from the others.</summary>
        public IReadOnlyList<Brush> Sample => [.. new[] { ThemeColour.Window, ThemeColour.Panels, ThemeColour.Buttons, ThemeColour.ButtonText, ThemeColour.Text }.Select(x => new SolidColorBrush(Choice.Palette[x]))];

        public void Update()
        {
            if (Choice.Custom is { } custom)
                Choice = Choice with { Name = custom.Name };
            OnPropertyChanged(nameof(Name));
            OnPropertyChanged(nameof(Sample));
        }
    }

    /// <summary>One colour of a theme.</summary>
    public sealed class ThemeSwatchVM(ThemeColour colour, string group, string name, string description) : ODObservableObject
    {
        public ThemeColour Colour { get; } = colour;
        public string Group { get; } = group;
        public string Name { get; } = name;
        public string Description { get; } = description;

        private Color value;
        public Color Value
        {
            get => value;
            set
            {
                this.value = value;
                Brush = new SolidColorBrush(value);
                Brush.Freeze();
                OnPropertyChanged(nameof(Value));
                OnPropertyChanged(nameof(Brush));
                OnPropertyChanged(nameof(Hex));
            }
        }

        public Brush Brush { get; private set; } = Brushes.Transparent;
        public string Hex => string.Create(CultureInfo.InvariantCulture, $"#{value.R:X2}{value.G:X2}{value.B:X2}");

        public static IReadOnlyList<ThemeSwatchVM> CreateAll() =>
        [
            new(ThemeColour.Text, Loc.Get("Text"), Loc.Get("Text"), Loc.Get("Most of the writing")),
            new(ThemeColour.Headings, Loc.Get("Text"), Loc.Get("Headings"), Loc.Get("Titles and names")),
            new(ThemeColour.DisabledText, Loc.Get("Text"), Loc.Get("Disabled"), Loc.Get("Anything that can't be used just now")),
            new(ThemeColour.Window, Loc.Get("Backgrounds"), Loc.Get("Window"), Loc.Get("Behind the panels")),
            new(ThemeColour.Panels, Loc.Get("Backgrounds"), Loc.Get("Panels"), Loc.Get("Behind most of the writing")),
            new(ThemeColour.AlternateRows, Loc.Get("Backgrounds"), Loc.Get("Alternate rows"), Loc.Get("Every second row of a table")),
            new(ThemeColour.TextBoxes, Loc.Get("Backgrounds"), Loc.Get("Text boxes"), Loc.Get("Where you type")),
            new(ThemeColour.Bars, Loc.Get("Backgrounds"), Loc.Get("Bars"), Loc.Get("The title, navigation and status bars")),
            new(ThemeColour.Buttons, Loc.Get("Buttons"), Loc.Get("Buttons"), Loc.Get("Buttons and drop-down lists")),
            new(ThemeColour.ButtonText, Loc.Get("Buttons"), Loc.Get("Button text"), Loc.Get("Writing and icons on buttons")),
            new(ThemeColour.NavigationButtons, Loc.Get("Buttons"), Loc.Get("Navigation buttons"), Loc.Get("The ones on the left")),
            new(ThemeColour.Highlight, Loc.Get("Lines and highlights"), Loc.Get("Highlight"), Loc.Get("Under the mouse, and selected rows")),
            new(ThemeColour.Borders, Loc.Get("Lines and highlights"), Loc.Get("Borders"), Loc.Get("Around text boxes and tables")),
        ];
    }
}
