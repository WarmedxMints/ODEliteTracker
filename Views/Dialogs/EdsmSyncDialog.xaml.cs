using ODEliteTracker.EDSM;
using ODEliteTracker.Localisation;
using ODEliteTracker.ViewModels.ModelViews.SystemMap;
using ODMVVM.Views;
using System.Windows;

namespace ODEliteTracker.Views.Dialogs
{
    /// <summary>Asks how much of the journals to send to EDSM, when there is a lot or the user wants to choose.</summary>
    public partial class EdsmSyncDialog : ODWindowBase
    {
        private static bool isShown;

        private readonly EdsmBacklog backlog;
        private readonly Func<DateTime, Task<int>> count;
        private DateTime from;

        /// <param name="count">How many events there are to send after a time.</param>
        public EdsmSyncDialog(EdsmBacklog backlog, Func<DateTime, Task<int>> count)
        {
            this.backlog = backlog;
            this.count = count;
            from = backlog.SentUntilUtc > DateTime.MinValue ? backlog.SentUntilUtc : DateTime.UtcNow.AddDays(-7);
            FromPicker = new(() => from, SetFrom);
            InitializeComponent();
            DateArea.DataContext = this;

            Message.Text = GetMessage(backlog);
            All.Content = Loc.Format($"Send All ({backlog.Unsent:N0})");
            All.IsEnabled = backlog.Unsent > 0;
            _ = CountLastDayAsync();
            SetFrom(from);
        }

        public GameDatePickerVM FromPicker { get; }

        /// <summary>Everything after this is to be sent. Null to leave it for now.</summary>
        public DateTime? Result { get; private set; }

        /// <summary>Can be called from any thread.</summary>
        public static void Ask(EdsmLogProcessor processor, EdsmBacklog backlog)
        {
            Application.Current?.Dispatcher.InvokeAsync(() =>
            {
                // Verifying the key asks twice
                if (isShown)
                    return;

                isShown = true;
                try
                {
                    var dialog = new EdsmSyncDialog(backlog, x => processor.CountUnsentAsync(backlog.CommanderId, x));
                    if (Application.Current.MainWindow is { IsVisible: true } window)
                        dialog.Owner = window;
                    dialog.ShowDialog();
                    if (dialog.Result is { } afterUtc)
                        processor.SendFrom(backlog.CommanderId, afterUtc);
                }
                finally
                {
                    isShown = false;
                }
            });
        }

        private static string GetMessage(EdsmBacklog backlog)
        {
            if (backlog.Unsent == 0)
                return Loc.Format($"Everything in CMDR {backlog.CommanderName}'s journals has been sent to EDSM. You can send some of it again if you need to.");

            var text = Loc.Count(backlog.Unsent, $"There is {backlog.Unsent:N0} event in CMDR {backlog.CommanderName}'s journals that hasn't been sent to EDSM from here.",
                                                 $"There are {backlog.Unsent:N0} events in CMDR {backlog.CommanderName}'s journals that haven't been sent to EDSM from here.");
            return backlog.SentUntilUtc > DateTime.MinValue ? $"{text} {Loc.Format($"The last was sent on {backlog.SentUntilUtc.ToLocalTime():g}.")}" : text;
        }

        private void SetFrom(DateTime date)
        {
            from = date;
            FromButton.Content = date.ToLocalTime().ToString("g");
            _ = CountFromAsync(date);
        }

        private async Task CountFromAsync(DateTime date)
        {
            SetFromCount("...");
            var found = await count(date);
            // Another day can be chosen while counting
            if (from == date)
                SetFromCount(found.ToString("N0"));
        }

        private void SetFromCount(string found) => From.Content = Loc.Format($"Send From ({found})");

        private async Task CountLastDayAsync()
        {
            SetLastDayCount("...");
            SetLastDayCount((await count(DateTime.UtcNow.AddDays(-1))).ToString("N0"));
        }

        private void SetLastDayCount(string found) => LastDay.Content = Loc.Format($"Send Last 24 Hours ({found})");

        private void All_Click(object sender, RoutedEventArgs e) => Choose(backlog.SentUntilUtc);
        private void LastDay_Click(object sender, RoutedEventArgs e) => Choose(DateTime.UtcNow.AddDays(-1));
        private void From_Click(object sender, RoutedEventArgs e) => Choose(from);
        private void Nothing_Click(object sender, RoutedEventArgs e) => Choose(DateTime.UtcNow);

        private void Choose(DateTime afterUtc)
        {
            Result = afterUtc;
            Close();
        }
    }
}
