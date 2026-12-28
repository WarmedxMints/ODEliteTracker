using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODEliteTracker.EventServer;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Services;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.History;
using ODMVVM.Commands;
using ODMVVM.Services.MessageBox;
using ODMVVM.ViewModels;
using System.Windows;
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

        /// <summary>All of them, as each has their own tick.</summary>
        public IReadOnlyCollection<JournalCommanderVM> Commanders { get; set; } = [];
        /// <summary>The one chosen in the settings, which doesn't have to be the one in use.</summary>
        public JournalCommanderVM? Commander { get; set; }

        /// <summary>Asks whether to send for the commander with this name.</summary>
        public Func<string, bool> AskToSend { get; set; } = name => ODDialogService.ShowWithOwner(
            null,
            Loc.Get("Event Server"),
            Loc.Format($"Send events to this server for {name}?\nOther commanders can be turned on in the Send Events column."),
            MessageBoxButton.YesNo) == MessageBoxResult.Yes;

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

        /// <summary>Shows what is saved, after the commanders have been read.</summary>
        public void LoadCommanders()
        {
            UpdateCanSend();
            foreach (var cmdr in Commanders)
                cmdr.LoadSendEvents(cmdr.CanSendEvents && Settings.Commanders.Contains(cmdr.Name));
            UpdateStatus();
        }

        public void SaveCommanders()
        {
            foreach (var cmdr in Commanders)
            {
                if (cmdr.SendEvents && cmdr.CanSendEvents)
                    Settings.Commanders.Add(cmdr.Name);
                else
                    Settings.Commanders.Remove(cmdr.Name);
            }
            service.ApplySettings();
            settingsStore.SaveSettings();
            UpdateStatus();
        }

        private void UpdateCanSend()
        {
            foreach (var cmdr in Commanders)
                cmdr.CanSendEvents = Settings.Address.Length > 0 && !cmdr.IsLegacy;
        }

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
            {
                Settings.Commanders.Clear();
                foreach (var cmdr in Commanders)
                    cmdr.LoadSendEvents(false);
            }
            service.ApplySettings();
            UpdateCanSend();

            if (newAddress.Length == 0)
            {
                Status = string.Empty;
                settingsStore.SaveSettings();
                return;
            }

            Status = Loc.Get("Testing...");
            var (isAccepted, result) = await service.TestAsync(Commander?.Name ?? string.Empty, logProcessor.GameVersion);
            Status = result;

            if (isAccepted && Commander is { CanSendEvents: true } chosen && !Settings.Commanders.Contains(chosen.Name) && AskToSend(chosen.Name))
            {
                Settings.Commanders.Add(chosen.Name);
                chosen.LoadSendEvents(true);
                service.ApplySettings();
            }
            Status = GetWhatIsMissing() is { Length: > 0 } missing ? $"{result}\n{missing}" : result;

            // Otherwise they are only saved when the app is closed, and would be lost if it crashed
            if (isAccepted)
                settingsStore.SaveSettings();
        }

        private void OnFilterChanged(object? sender, EventArgs e)
        {
            service.ApplySettings();
            UpdateStatus();
        }

        private void UpdateStatus()
            => Status = GetWhatIsMissing() is { Length: > 0 } missing ? missing : service.Status;

        /// <summary>What still has to be done before anything is sent, or it looks as if it isn't working.</summary>
        private string GetWhatIsMissing()
        {
            if (Settings.Address.Length == 0)
                return string.Empty;
            if (Settings.Events.Count == 0)
                return Loc.Get("Choose the events to send");
            return Settings.Commanders.Count == 0 ? Loc.Get("Tick Send Events for a commander, then select Save Changes") : string.Empty;
        }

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
