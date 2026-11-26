using ToastNotifications.Core;

namespace ODEliteTracker.Notifications.ExplorationNotifications
{
    /// <summary>
    /// Interaction logic for ExoBioNotificationPart.xaml
    /// </summary>
    public partial class ExoBioNotificationPart : NotificationDisplayPart
    {
        public ExoBioNotificationPart(ExoBioNotification bioNotification)
        {
            InitializeComponent();
            Bind(bioNotification);
        }

        private void CloseButton_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            this.OnClose();
        }
    }
}
