using ODEliteTracker.Models;
using ODEliteTracker.Models.Settings;
using ODMVVM.Commands;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Interaction logic for ExplorationContentControl.xaml
    /// </summary>
    public partial class ExplorationContentControl : UserControl
    {
        public ExplorationContentControl()
        {
            InitializeComponent();
            ChangeControlCommand = new ODRelayCommand<ExplorationControl>(ChangeControl, (control) =>
            {
                if (ViewSettings == null)
                    return true;
                return ViewSettings.CanSelectView(control, Index);
                });
        }

        public ICommand ChangeControlCommand { get; }

        public int Index
        {
            get { return (int)GetValue(IndexProperty); }
            set { SetValue(IndexProperty, value); }
        }

        // Using a DependencyProperty as the backing store for Index.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty IndexProperty =
            DependencyProperty.Register(nameof(Index), typeof(int), typeof(ExplorationContentControl), new PropertyMetadata(-1));


        public ExplorationViewSettings ViewSettings
        {
            get { return (ExplorationViewSettings)GetValue(ViewSettingsProperty); }
            set { SetValue(ViewSettingsProperty, value); }
        }

        // Using a DependencyProperty as the backing store for ViewSettings.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty ViewSettingsProperty =
            DependencyProperty.Register(nameof(ViewSettings), typeof(ExplorationViewSettings), typeof(ExplorationContentControl), new PropertyMetadata());

        public ExplorationControl ExplorationControl
        {
            get { return (ExplorationControl)GetValue(ExplorationControlProperty); }
            set { SetValue(ExplorationControlProperty, value); }
        }

        // Using a DependencyProperty as the backing store for ExplorationControl.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty ExplorationControlProperty =
            DependencyProperty.Register(nameof(ExplorationControl), typeof(ExplorationControl), typeof(ExplorationContentControl),
                new FrameworkPropertyMetadata(ExplorationControl.CurrentSystem) 
                { 
                    BindsTwoWayByDefault = true, 
                    DefaultUpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged,
                });

        private void ChangeControl(ExplorationControl control)
        {           
            ViewSettings.ChangeView(control, Index);
            ControlPopup.ClosePopup();
        }
    }
}
