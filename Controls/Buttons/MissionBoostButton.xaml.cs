using ODEliteTracker.Models.Settings;
using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Controls.Buttons
{
    /// <summary>
    /// Reusable squadron mission boost button. Opens a popup to choose the boost scope and squadron faction.
    /// </summary>
    public partial class MissionBoostButton : UserControl
    {
        public MissionBoostButton()
        {
            InitializeComponent();
        }

        public MissionBoostSettings? BoostSettings
        {
            get => (MissionBoostSettings?)GetValue(BoostSettingsProperty);
            set => SetValue(BoostSettingsProperty, value);
        }

        public static readonly DependencyProperty BoostSettingsProperty =
            DependencyProperty.Register(nameof(BoostSettings), typeof(MissionBoostSettings), typeof(MissionBoostButton), new PropertyMetadata(null));
    }
}
