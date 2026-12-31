using ODJournalDatabase.JournalManagement;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews
{
    public class JournalCommanderVM(JournalCommander cmdr) : ODObservableObject
    {
        public string Name => cmdr.Name;
        public int Id => cmdr.Id;
        public int MigratedTo => cmdr.MigratedTo;
        public bool IsLegacy => cmdr.IsLegacy;
        public bool CanEditEdsm => !IsLegacy;
        private string journalPath = cmdr.JournalPath ?? string.Empty;
        public string JournalPath
        {
            get => journalPath;
            set
            {
                journalPath = value;
                OnPropertyChanged(nameof(JournalPath));
            }
        }

        private bool isHidden = cmdr.IsHidden;
        public bool IsHidden
        {
            get => isHidden;
            set
            {
                isHidden = value;
                OnPropertyChanged(nameof(IsHidden));
            }
        }

        private bool useCAPI = cmdr.UseCAPI;
        public bool UseCAPI
        {
            get => useCAPI;
            set
            {
                useCAPI = value;
                OnPropertyChanged(nameof(UseCAPI));
            }
        }

        public int UseEDDNint = cmdr.UseEddn;
        public bool UseEDDN
        {
            get => UseEDDNint > 0;
            set
            {
                UseEDDNint = value ? 1 : 0;
                OnPropertyChanged(nameof(UseEDDN));
            }
        }

        public int UseEDSMint = cmdr.UseEdsm;
        public bool UseEDSM
        {
            get => UseEDSMint > 0;
            set
            {
                UseEDSMint = value ? 1 : 0;
                OnPropertyChanged(nameof(UseEDSM));
                OnPropertyChanged(nameof(CanUseEdsm));
                EdsmVerificationMessage = string.Empty;
            }
        }

        private string edsmCommanderName = string.IsNullOrWhiteSpace(cmdr.EdsmCommanderName)
            ? cmdr.EffectiveEdsmCommanderName
            : cmdr.EdsmCommanderName;
        public string EdsmCommanderName
        {
            get => edsmCommanderName;
            set
            {
                edsmCommanderName = value;
                OnPropertyChanged(nameof(EdsmCommanderName));
                EdsmVerificationMessage = string.Empty;
            }
        }

        private string edsmApiKey = cmdr.EdsmApiKey ?? string.Empty;
        public string EdsmApiKey
        {
            get => edsmApiKey;
            set
            {
                edsmApiKey = value;
                OnPropertyChanged(nameof(EdsmApiKey));
                OnPropertyChanged(nameof(CanUseEdsm));
                EdsmVerificationMessage = string.Empty;
            }
        }

        private string edsmVerificationMessage = string.Empty;
        public string EdsmVerificationMessage
        {
            get => edsmVerificationMessage;
            set
            {
                edsmVerificationMessage = value;
                OnPropertyChanged(nameof(EdsmVerificationMessage));
            }
        }

        private bool isVerifyingEdsm;
        public bool IsVerifyingEdsm
        {
            get => isVerifyingEdsm;
            set
            {
                isVerifyingEdsm = value;
                OnPropertyChanged(nameof(IsVerifyingEdsm));
            }
        }

        public bool NeedsEdsmPrompt => UseEDSMint == -1 && !IsLegacy;
        public bool CanUseEdsm => UseEDSMint == 1 && !IsLegacy && !string.IsNullOrWhiteSpace(EdsmApiKey);

        //Inara
        private bool _useInara = cmdr.UseInara;
        public bool UseInara
        {
            get => _useInara;
            set
            {
                if (_useInara == value) return;
                _useInara = value;
                OnPropertyChanged(nameof(UseInara));
            }
        }
        private string _inaraCommanderName = cmdr.InaraCommanderName;
        public string InaraCommanderName
        {
            get => _inaraCommanderName;
            set
            {
                if (_inaraCommanderName == value) return;
                _inaraCommanderName = value;
                OnPropertyChanged(nameof(InaraCommanderName));
            }
        }
        private string _inaraApiKey = cmdr.InaraApiKey;
        public string InaraApiKey
        {
            get => _inaraApiKey;
            set
            {
                if (_inaraApiKey == value) return;
                _inaraApiKey = value;
                OnPropertyChanged(nameof(InaraApiKey));
            }
        }
        private bool _isVerifyingInara;
        public bool IsVerifyingInara
        {
            get => _isVerifyingInara;
            set
            {
                if (_isVerifyingInara == value) return;
                _isVerifyingInara = value;
                OnPropertyChanged(nameof(IsVerifyingInara));
            }
        }
        private string _inaraVerificationMessage = string.Empty;
        public string InaraVerificationMessage
        {
            get => _inaraVerificationMessage;
            set
            {
                if (_inaraVerificationMessage == value) return;
                _inaraVerificationMessage = value;
                OnPropertyChanged(nameof(InaraVerificationMessage));
            }
        }
        public bool CanUseInara => !IsLegacy;

        // Kept with the event server's settings, not in the database
        private bool sendEvents;
        public bool SendEvents
        {
            get => sendEvents;
            set
            {
                if (sendEvents == value) return;
                sendEvents = value;
                OnPropertyChanged(nameof(SendEvents));
            }
        }
        private bool canSendEvents;
        public bool CanSendEvents
        {
            get => canSendEvents;
            set
            {
                if (canSendEvents == value) return;
                canSendEvents = value;
                OnPropertyChanged(nameof(CanSendEvents));
            }
        }

        // Kept with the settings, not in the database
        private bool reopenWindows = true;
        public bool ReopenWindows
        {
            get => reopenWindows;
            set
            {
                if (reopenWindows == value) return;
                reopenWindows = value;
                OnPropertyChanged(nameof(ReopenWindows));
            }
        }

        #region Unsaved changes
        private sealed record Choices(string JournalPath, bool IsHidden, bool UseCAPI, bool UseEDDN, bool UseEDSM, string EdsmName, string EdsmKey,
            bool UseInara, string InaraName, string InaraKey, bool SendEvents, bool ReopenWindows);

        private Choices? saved;

        private Choices GetChoices() => new(JournalPath, IsHidden, UseCAPI, UseEDDN, UseEDSM, EdsmCommanderName?.Trim() ?? string.Empty, EdsmApiKey?.Trim() ?? string.Empty,
            UseInara, InaraCommanderName?.Trim() ?? string.Empty, InaraApiKey?.Trim() ?? string.Empty, SendEvents, ReopenWindows);

        /// <summary>Changing something back again leaves nothing to save.</summary>
        public bool HasUnsavedChanges => saved is not null && saved != GetChoices();

        public void MarkSaved() => saved = GetChoices();

        /// <summary>For when it is already saved, without counting the user's other changes as saved too.</summary>
        public void LoadSendEvents(bool value)
        {
            if (saved is not null)
                saved = saved with { SendEvents = value };
            SendEvents = value;
        }
        #endregion

        /// <summary>
        /// Converts the current ViewModel state back into a <see cref="JournalCommander"/> record for persistence.
        /// </summary>
        public JournalCommander ToRecord() =>
            new(Id,
                Name,
                JournalPath,
                cmdr.LastFile,
                IsHidden,
                UseCAPI,
                MigratedTo,
                UseEDDNint,
                UseEDSMint,
                EdsmCommanderName.Trim(),
                EdsmApiKey.Trim(),
                UseInara,
                InaraCommanderName,
                InaraApiKey)
            {
                LastEdsmSyncUtc = cmdr.LastEdsmSyncUtc,
                LastInaraSyncUtc = cmdr.LastInaraSyncUtc
            };
    }
}