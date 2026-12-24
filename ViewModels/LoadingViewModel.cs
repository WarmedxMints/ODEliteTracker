using System.Text.RegularExpressions;
using ODEliteTracker.Localisation;
using ODJournalDatabase.JournalManagement;
using ODMVVM.Commands;
using ODMVVM.Events;
using ODMVVM.ViewModels;
using System.Windows;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels
{
    public sealed class LoadingViewModel : ODViewModel
    {
        public override string ToString()
        {
            return Loc.Get("Loading View");
        }

        public LoadingViewModel(JournalEventParser eventParser)
        {
            this.eventParser = eventParser;

            this.eventParser.LoadingStatusUpdate += EventParser_LoadingStatusUpdate;

            OpenUrlCommand = new ODRelayCommand<string>(OpenUrl);
        }

        public override bool IsLive => false;
        private readonly JournalEventParser eventParser;

        public ODEventHandler<bool> Loading = new();
        private string statusText = string.Empty;
        public string StatusText
        {
            get => statusText;
            set
            {
                statusText = value;
                OnPropertyChanged(nameof(StatusText));
            }
        }
        private int percentage;
        public int Percentage
        {
            get => percentage;
            set
            {
                percentage = value;
                OnPropertyChanged(nameof(Percentage));
            }
        }

        public ICommand OpenUrlCommand { get; }

        private void OpenUrl(string? url)
        {
            if (string.IsNullOrEmpty(url))
                return;
            ODMVVM.Helpers.OperatingSystem.OpenUrl(url);
        }

        public void StartLoading(object sender)
        {
            StatusText = Loc.Get("Loading...");
            Percentage = 0;
            Loading.Invoke(sender, true);
        }

        public void FinishLoading(object sender)
        {
            Loading.Invoke(sender, false);
            StatusText = Loc.Get("Loading...");
            Percentage = 0;
        }

        // These come from the journal library, which is in English. Anything else is the name of a log file
        private static readonly string[] statuses =
        [
            Loc.Later("No Journal Logs Found"),
            Loc.Later("No Commanders Found"),
            Loc.Later("Scanning for Log Files..."),
            Loc.Later("Loading...")
        ];

        private static string TranslateStatus(string text)
        {
            if (statuses.Contains(text))
                return Loc.Get(text);

            if (Regex.Match(text, "^(Grabbing|Parsing) (.+) Logs$") is { Success: true } match)
            {
                var store = match.Groups[2].Value;
                return match.Groups[1].Value == "Grabbing" ? Loc.Format($"Grabbing {store} Logs") : Loc.Format($"Parsing {store} Logs");
            }

            return text;
        }

        private void EventParser_LoadingStatusUpdate(object? sender, (string text, int percentage) e)
        {
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                StatusText = TranslateStatus(e.text);
                Percentage = e.percentage;
            });
        }

        public override void Dispose()
        {
            this.eventParser.LoadingStatusUpdate -= EventParser_LoadingStatusUpdate;
        }
    }
}