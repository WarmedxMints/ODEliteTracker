using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODEliteTracker.EventServer;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.History;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews
{
    /// <summary>The settings for sending journal events to the user's own server.</summary>
    public sealed class EventServerVM : ODObservableObject, IDisposable
    {
        private readonly EventServerService service;
        private readonly EventServerLogProcessor logProcessor;
        private readonly SettingsStore settingsStore;

        public EventServerVM(EventServerService service, EventServerLogProcessor logProcessor, SettingsStore settingsStore)
        {
            this.service = service;
            this.logProcessor = logProcessor;
            this.settingsStore = settingsStore;

            address = Settings.Address;
            code = Settings.Code;
            status = service.Status;
            Filter = new(Settings.Events, true, EventServerEvents.All, EventServerEvents.Groups);
            Filter.Changed += OnFilterChanged;
            SaveCommand = new ODAsyncRelayCommand(OnSave);
            service.StateChanged += OnServiceStateChanged;
        }

        private EventServerSettings Settings => settingsStore.EventServerSettings;

        private JournalCommanderVM? commander;
        /// <summary>The one chosen in the settings, which doesn't have to be the one in use.</summary>
        public JournalCommanderVM? Commander
        {
            get => commander;
            set
            {
                commander = value;
                OnPropertyChanged(nameof(CanSend));
                OnPropertyChanged(nameof(IsOn));
                OnPropertyChanged(nameof(IsOnText));
            }
        }

        public HistoryEventFilter Filter { get; }
        public ICommand SaveCommand { get; }

        private string address;
        public string Address
        {
            get => address;
            set
            {
                address = value;
                OnPropertyChanged(nameof(Address));
            }
        }

        private string code;
        public string Code
        {
            get => code;
            set
            {
                code = value;
                OnPropertyChanged(nameof(Code));
            }
        }

        public bool CanSend => Settings.Address.Length > 0 && Commander is { IsLegacy: false };

        public bool IsOn
        {
            get => Commander is { } cmdr && Settings.Commanders.Contains(cmdr.Name);
            set
            {
                if (Commander?.Name is not { } name)
                    return;

                if (value)
                    Settings.Commanders.Add(name);
                else
                    Settings.Commanders.Remove(name);
                service.ApplySettings();
                OnPropertyChanged(nameof(IsOn));
                UpdateStatus();
            }
        }

        public string IsOnText => Loc.Format($"Send Events For {Commander?.Name}");

        private string status;
        public string Status
        {
            get => status;
            private set
            {
                status = value;
                OnPropertyChanged(nameof(Status));
            }
        }

        /// <summary>Everything in the last message, so the user can see what leaves their computer.</summary>
        public string LastSent => service.LastSent.Length == 0
            ? Loc.Get("Nothing has been sent since the app was started")
            : JToken.Parse(service.LastSent).ToString(Formatting.Indented);

        private async Task OnSave()
        {
            var newAddress = Address.Trim();
            var newCode = Code.Trim();

            if (newAddress.Length > 0 && !EventServerService.TryGetAddress(newAddress, out _))
            {
                Status = Loc.Get("Enter an address that starts with https://");
                return;
            }
            if (!EventServerService.IsValidCode(newCode))
            {
                Status = Loc.Get("The code can only have English letters, numbers and symbols, without spaces");
                return;
            }

            Settings.Address = Address = newAddress;
            Settings.Code = Code = newCode;
            // Another address entered later shouldn't be sent to until they say so
            if (newAddress.Length == 0)
                Settings.Commanders.Clear();
            service.ApplySettings();
            OnPropertyChanged(nameof(CanSend));
            OnPropertyChanged(nameof(IsOn));

            if (newAddress.Length == 0)
            {
                Status = string.Empty;
                return;
            }

            Status = Loc.Get("Testing...");
            Status = await service.TestAsync(Commander?.Name ?? string.Empty, logProcessor.GameVersion);
        }

        private void OnFilterChanged(object? sender, EventArgs e)
        {
            service.ApplySettings();
            UpdateStatus();
        }

        private void UpdateStatus()
            => Status = IsOn && Settings.Events.Count == 0 ? Loc.Get("Choose the events to send") : string.Empty;

        // From another thread, which bindings to a single property can handle
        private void OnServiceStateChanged(object? sender, EventArgs e)
        {
            Status = service.Status;
            OnPropertyChanged(nameof(LastSent));
        }

        public void Dispose()
        {
            Filter.Changed -= OnFilterChanged;
            service.StateChanged -= OnServiceStateChanged;
        }
    }
}
