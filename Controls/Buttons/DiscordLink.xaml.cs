using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ODEliteTracker.Controls.Buttons
{
    /// <summary>
    /// Opens the invite to the app's Discord server
    /// </summary>
    public partial class DiscordLink : Button
    {
        public const string InviteUrl = "https://discord.gg/PsJm8YkFsr";

        public DiscordLink()
        {
            InitializeComponent();
            // The same as the text unless it is given its own
            SetResourceReference(LogoBrushProperty, "Header");
        }

        public Brush? LogoBrush
        {
            get => (Brush?)GetValue(LogoBrushProperty);
            set => SetValue(LogoBrushProperty, value);
        }

        public static readonly DependencyProperty LogoBrushProperty =
            DependencyProperty.Register(nameof(LogoBrush), typeof(Brush), typeof(DiscordLink));

        protected override void OnClick()
        {
            base.OnClick();
            ODMVVM.Helpers.OperatingSystem.OpenUrl(InviteUrl);
        }
    }
}
