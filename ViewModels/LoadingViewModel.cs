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
            return "Loading View";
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
            StatusText = "Loading...";
            Percentage = 0;
            Loading.Invoke(sender, true);
        }

        public void FinishLoading(object sender)
        {
            Loading.Invoke(sender, false);
            StatusText = "Loading...";
            Percentage = 0;
        }

        private void EventParser_LoadingStatusUpdate(object? sender, (string text, int percentage) e)
        {
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                StatusText = e.text;
                Percentage = e.percentage;
            });
        }

        public override void Dispose()
        {
            this.eventParser.LoadingStatusUpdate -= EventParser_LoadingStatusUpdate;
        }
    }
}
