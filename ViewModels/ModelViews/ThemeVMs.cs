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
        public string Name => Choice.Name;
        public bool IsCustom => Choice.Custom != null;
        public string Kind => IsCustom ? "Yours" : "Built in";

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
            new(ThemeColour.Text, "Text", "Text", "Most of the writing"),
            new(ThemeColour.Headings, "Text", "Headings", "Titles and names"),
            new(ThemeColour.DisabledText, "Text", "Disabled", "Anything that can't be used just now"),
            new(ThemeColour.Window, "Backgrounds", "Window", "Behind the panels"),
            new(ThemeColour.Panels, "Backgrounds", "Panels", "Behind most of the writing"),
            new(ThemeColour.AlternateRows, "Backgrounds", "Alternate rows", "Every second row of a table"),
            new(ThemeColour.TextBoxes, "Backgrounds", "Text boxes", "Where you type"),
            new(ThemeColour.Bars, "Backgrounds", "Bars", "The title, navigation and status bars"),
            new(ThemeColour.Buttons, "Buttons", "Buttons", "Buttons and drop-down lists"),
            new(ThemeColour.ButtonText, "Buttons", "Button text", "Writing and icons on buttons"),
            new(ThemeColour.NavigationButtons, "Buttons", "Navigation buttons", "The ones on the left"),
            new(ThemeColour.Highlight, "Lines and highlights", "Highlight", "Under the mouse, and selected rows"),
            new(ThemeColour.Borders, "Lines and highlights", "Borders", "Around text boxes and tables"),
        ];
    }
}
