using ToastNotifications.Core;

namespace ODEliteTracker.Notifications.ExplorationNotifications
{
    /// <summary>
    /// Interaction logic for ExoValuableBodyNotificationPart.xaml
    /// </summary>
    public partial class ExoValuableBodyNotificationPart : NotificationDisplayPart
    {
        public ExoValuableBodyNotificationPart(ExoValuableBodyNotification exoValuableBodyNotification)
        {
            InitializeComponent();
            Bind(exoValuableBodyNotification);

        }

        private void CloseButton_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            this.OnClose();
        }
    }
}
