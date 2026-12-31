using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Stores;
using ODMVVM.Commands;
using ODMVVM.Services.MessageBox;
using ODMVVM.ViewModels;
using System.IO;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Mining
{
    /// <summary>What to do when the Rhino gets too far from one of its rigs.</summary>
    public sealed class FarRigAlertVM : ODObservableObject
    {
        private readonly SettingsStore settings;

        public FarRigAlertVM(SettingsStore settings)
        {
            this.settings = settings;
            SelectCommand = new ODRelayCommand(_ => Select());
            ClearCommand = new ODRelayCommand(_ => SetFile(null));
            PlayCommand = new ODAsyncRelayCommand(Play, () => CanPlay);
        }

        public ICommand SelectCommand { get; }
        public ICommand ClearCommand { get; }
        public ICommand PlayCommand { get; }

        private MiningViewSettings Mining => settings.MiningViewSettings;

        /// <summary>The same one as in the notification settings.</summary>
        public bool ShowCard
        {
            get => settings.NotificationSettings.Options.HasFlag(NotificationOptions.FarRig);
            set
            {
                if (value)
                    settings.NotificationSettings.Options |= NotificationOptions.FarRig;
                else
                    settings.NotificationSettings.Options &= ~NotificationOptions.FarRig;
                OnPropertyChanged(nameof(ShowCard));
            }
        }

        public bool PlaySound
        {
            get => Mining.PlayFarRigSound;
            set
            {
                Mining.PlayFarRigSound = value;
                OnPropertyChanged(nameof(PlaySound));
            }
        }

        public string File => string.IsNullOrEmpty(Mining.FarRigSound) ? Loc.Get("System Beep") : Path.GetFileName(Mining.FarRigSound);
        public bool HasFile => !string.IsNullOrEmpty(Mining.FarRigSound);

        public float Volume
        {
            get => Mining.FarRigVolume;
            set
            {
                Mining.FarRigVolume = value;
                OnPropertyChanged(nameof(Volume));
            }
        }

        private bool canPlay = true;
        public bool CanPlay
        {
            get => canPlay;
            private set
            {
                canPlay = value;
                OnPropertyChanged(nameof(CanPlay));
            }
        }

        private void Select()
        {
            var file = ODDialogService.OpenFileDialog(Loc.Get("Select wave or mp3 file"), "wav | mp3", $"{Loc.Get("Sound files")}|*.wav;*.mp3");
            if (!string.IsNullOrEmpty(file))
                SetFile(file);
        }

        private void SetFile(string? file)
        {
            Mining.FarRigSound = file;
            OnPropertyChanged(nameof(File));
            OnPropertyChanged(nameof(HasFile));
        }

        private async Task Play()
        {
            CanPlay = false;
            await AudioPlayer.PlayFile(Mining.FarRigSound, Mining.FarRigVolume).ConfigureAwait(true);
            CanPlay = true;
        }
    }
}
