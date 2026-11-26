using Hardcodet.Wpf.TaskbarNotification;
using System.Drawing;
using System.IO;
using System.Windows;

namespace ODEliteTracker.Services
{
    public sealed class TaskbarNofiticationService
    {
        private TaskbarIcon? taskbarIcon;

        internal void Initilise(TaskbarIcon? icon)
        {
            if (icon == null)
                return;

            taskbarIcon = icon;
        }

        public void ShowNotification(string title, string message, BalloonIcon icon = BalloonIcon.None, bool onlyWhenMinimized = true)
        {
            if (taskbarIcon == null) 
                return;

            Application.Current.Dispatcher.InvokeAsync(() =>
            {
                var mainWindow = Application.Current.MainWindow;
                bool isMinimizedOrHidden = mainWindow == null ||
                                           !mainWindow.IsVisible ||
                                           mainWindow.WindowState == WindowState.Minimized;

                if (!onlyWhenMinimized || isMinimizedOrHidden)
                {
                    if (icon == BalloonIcon.None)
                    {
                        var odIcon = LoadResizedIcon("Assets/OD.ico");

                        taskbarIcon.ShowBalloonTip(title, message, odIcon, true);
                        return;
                    }

                    taskbarIcon.ShowBalloonTip(title, message, icon);
                }
            });
        }

        public Icon LoadResizedIcon(string relativePath, int width = 32, int height = 32)
        {
            var uri = new Uri($"pack://application:,,,/{relativePath.TrimStart('/')}");
            var streamInfo = Application.GetResourceStream(uri)
                             ?? throw new FileNotFoundException($"Icon not found: {relativePath}");

            using var stream = streamInfo.Stream;
            using var original = new Icon(stream);

            return new Icon(original, width, height);
        }
    }
}
