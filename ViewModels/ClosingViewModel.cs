using ODEliteTracker.Localisation;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels
{


    public partial class ClosingViewModel : ODViewModel
    {
        private readonly CancellationTokenSource _cts = new();

        public ClosingViewModel()
        {
            OpenUrlCommand = new ODRelayCommand<string>(OpenUrl);
        }

        private string _statusMessage = Loc.Get("Closing...");
        public string StatusMessage
        {
            get => _statusMessage;
            set
            {
                _statusMessage = value;
                OnPropertyChanged(nameof(StatusMessage));
            }
        }

        private int _percentage = 0;
        public int Percentage
        {
            get => _percentage;
            set
            {
                _percentage = value;
                OnPropertyChanged(nameof(Percentage));
            }
        }
        private bool _isIndeterminate = false;
        public bool IsIndeterminate
        {
            get => _isIndeterminate;
            set
            {
                _isIndeterminate = value;
                OnPropertyChanged(nameof(IsIndeterminate));
            }
        }

        public override bool IsLive => true;
        public ICommand OpenUrlCommand { get; }
        public CancellationToken Token => _cts.Token;
        private void OpenUrl(string? url)
        {
            if (string.IsNullOrEmpty(url))
                return;
            ODMVVM.Helpers.OperatingSystem.OpenUrl(url);
        }

        public override void Dispose()
        {
            _cts.Dispose();
        }

        public override string ToString()
        {
            return Loc.Get("Closing View");
        }
    }

}