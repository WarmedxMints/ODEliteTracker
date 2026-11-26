using ToastNotifications.Core;

namespace ODEliteTracker.Notifications.ExplorationNotifications
{
    /// <summary>
    /// Interaction logic for NewCodexEntriesNotificationPart.xaml
    /// </summary>
    public partial class NewCodexEntriesNotificationPart : NotificationDisplayPart
    {
        public NewCodexEntriesNotificationPart(NewCodexEntriesNotification newCodexEntriesNotification)
        {
            InitializeComponent();
            Bind(newCodexEntriesNotification);

        }

        private void CloseButton_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            //this.OnClose();
        }
    }
}
