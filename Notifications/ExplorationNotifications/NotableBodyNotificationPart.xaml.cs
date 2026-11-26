using ToastNotifications.Core;

namespace ODEliteTracker.Notifications.ExplorationNotifications
{
    /// <summary>
    /// Interaction logic for NotableBodyNotificationPart.xaml
    /// </summary>
    public partial class NotableBodyNotificationPart : NotificationDisplayPart
    {
        public NotableBodyNotificationPart(NotableBodyNotification bodyNotification)
        {
            InitializeComponent();
            Bind(bodyNotification);

        }

        private void CloseButton_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            this.OnClose();
        }
    }
}
