using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Engineering;
using ODMVVM.Commands;
using ODMVVM.Helpers.Engineering;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.Engineering
{
    /// <summary>A row in the foot search results.</summary>
    public sealed class FootSearchResultVM
    {
        public FootSearchResultVM(FootSearchResult result, Action<FootSearchResult, int> add)
        {
            Result = result;
            AddCommand = new ODRelayCommand(_ => add(result, result.Grade));

            //A modification goes on whatever is in the list, so there is no grade to choose
            if (result.Modification == null)
                Grades = [.. Enumerable.Range(2, FootEngineering.MaxGrade - 1).Select(x => new GradeOption(x, x <= result.Grade, new ODRelayCommand(_ => add(result, x))))];
        }

        public FootSearchResult Result { get; }
        public string GearName => Result.Gear.Name;
        public string? ModificationName => Result.Modification is { } modification ? $"+ {modification.Name}" : null;
        public IReadOnlyList<GradeOption> Grades { get; } = [];
        public bool IsModification => Result.Modification != null;
        public ICommand AddCommand { get; }
    }

    /// <param name="Modification">Null for the prompt.</param>
    public sealed record FootModificationChoice(FootModification? Modification, string Name);

    /// <summary>A modification on a row.</summary>
    /// <param name="IsDone">The commander's own suit or weapon already has it.</param>
    public sealed record FootModificationVM(string Name, string Details, bool IsDone, ICommand RemoveCommand);

    /// <summary>A suit or weapon in a foot wishlist.</summary>
    public sealed class FootWishlistItemVM : ODObservableObject
    {
        private readonly FootModificationChoice prompt = new(null, Loc.Get("Add modification"));

        private readonly Action changed;
        private readonly FootGear gear;
        private FootProgress progress;
        private bool isReplacingChoices;

        public FootWishlistItemVM(FootWishlistItem item, Action changed, Action<FootWishlistItemVM> remove)
        {
            Item = item;
            this.changed = changed;
            gear = FootEngineering.GetGear(item.Gear)!;
            progress = new(item, null, false);
            Choices = GetChoices();
            RemoveCommand = new ODRelayCommand(_ => remove(this));
        }

        public FootWishlistItem Item { get; }
        public string Name => gear.Name;
        public ICommand RemoveCommand { get; }

        public IReadOnlyList<GradeOption> Grades =>
            [.. Enumerable.Range(2, FootEngineering.MaxGrade - 1)
                          .Select(x => new GradeOption(x, x <= Item.Grade, new ODRelayCommand(_ => SetGrade(x), _ => FootEngineering.SlotsAt(x) >= Item.Modifications.Count)))];

        private void SetGrade(int grade)
        {
            if (Item.Grade == grade)
                return;

            Item.Grade = grade;
            OnPropertyChanged(nameof(Grades));
            changed();
        }

        #region Modifications
        public IReadOnlyList<FootModificationVM> Modifications =>
            [.. Item.Modifications.Select(x => new FootModificationVM(GetName(x), Loc.Format($"{string.Join(", ", FootEngineering.EngineersFor(x).Select(y => y.Name))}\nClick to take it off the list"),
                                                                      !progress.Modifications.Contains(x), new ODRelayCommand(_ => RemoveModification(x))))];

        public IReadOnlyList<FootModificationChoice> Choices { get; private set; }
        public bool CanAddModification => Item.Modifications.Count < FootEngineering.MaxSlots && Choices.Count > 1;

        /// <summary>Always goes back to the prompt after adding one.</summary>
        public FootModificationChoice? Choice
        {
            get => isReplacingChoices ? null : Choices[0];
            set
            {
                if (!isReplacingChoices && value?.Modification is { } modification)
                    AddModification(modification.FDEVName);
            }
        }

        public bool CanTake(FootModification modification) =>
            modification.AppliesTo(gear) && Item.Modifications.Count < FootEngineering.MaxSlots && !Item.Modifications.Contains(modification.FDEVName);

        public void AddModification(string fdevName)
        {
            Item.Modifications.Add(fdevName);
            //Each one needs a slot
            Item.Grade = Math.Max(Item.Grade, Item.Modifications.Count + 1);
            OnModificationsChanged();
        }

        private void RemoveModification(string fdevName)
        {
            Item.Modifications.Remove(fdevName);
            OnModificationsChanged();
        }

        private void OnModificationsChanged()
        {
            //A combo box shows nothing if its selection isn't cleared before its choices are replaced
            isReplacingChoices = true;
            OnPropertyChanged(nameof(Choice));
            Choices = GetChoices();
            OnPropertyChanged(nameof(Choices));
            isReplacingChoices = false;
            OnPropertyChanged(nameof(Choice));
            OnPropertyChanged(nameof(CanAddModification));
            OnPropertyChanged(nameof(Grades));
            changed();
        }

        private List<FootModificationChoice> GetChoices() =>
            [prompt, .. FootEngineering.ModificationsFor(gear).Where(x => !Item.Modifications.Contains(x.FDEVName)).Select(x => new FootModificationChoice(x, x.Name))];

        private string GetName(string fdevName) => FootEngineering.GetModification(gear, fdevName)?.Name ?? fdevName;
        #endregion

        #region Status
        private string status = string.Empty;
        public string Status
        {
            get => status;
            private set => SetProperty(ref status, value);
        }

        private bool isReady;
        /// <summary>Everything for this row alone is in the locker.</summary>
        public bool IsReady
        {
            get => isReady;
            private set => SetProperty(ref isReady, value);
        }

        public bool IsDone => progress.IsDone;

        private bool isShown = true;
        /// <summary>False while it is done and the list hides those.</summary>
        public bool IsShown
        {
            get => isShown;
            set => SetProperty(ref isShown, value);
        }

        private string? gearNote;
        /// <summary>What the commander's own one is like. Null if there is nothing to say.</summary>
        public string? GearNote
        {
            get => gearNote;
            private set => SetProperty(ref gearNote, value);
        }

        private string? engineerNote;
        public string? EngineerNote
        {
            get => engineerNote;
            private set => SetProperty(ref engineerNote, value);
        }

        /// <param name="isCompared">Whether the list is being compared with the commander's own suits and weapons.</param>
        public void UpdateStatus(FootProgress updated, Func<string, int> inLocker, Func<string, bool> isUnlocked, bool isCompared)
        {
            progress = updated;
            OnPropertyChanged(nameof(Modifications));

            GearNote = !isCompared || IsDone ? null
                : updated.NoRoom ? Loc.Get("Yours doesn't have the slots left, so this is for a new one")
                : updated.Owned == null ? Loc.Get("You don't have one to use")
                : GetOwnedNote(updated.Owned);

            var locked = updated.Modifications.Where(x => !FootEngineering.EngineersFor(x).Any(y => isUnlocked(y.Name))).Select(GetName).ToList();
            EngineerNote = locked.Count == 0 ? null : Loc.Format($"No engineer unlocked for {string.Join(", ", locked)}");

            var missing = FootRequirements.GetCost(updated).Count(x => inLocker(x.Key) < x.Value);
            IsReady = missing == 0;
            Status = IsDone ? Loc.Get("Done") : missing == 0 ? Loc.Get("Have the materials") : missing == 1 ? Loc.Get("Short of 1 material") : Loc.Format($"Short of {missing} materials");
        }

        private string GetOwnedNote(OwnedFootGear owned)
        {
            var extra = owned.Modifications.Where(x => !Item.Modifications.Contains(x, StringComparer.OrdinalIgnoreCase)).Select(GetName).ToList();
            return extra.Count == 0 ? Loc.Format($"Yours is grade {owned.Grade}") : Loc.Format($"Yours is grade {owned.Grade} and also has {string.Join(", ", extra)}");
        }

        /// <summary>For the list of what a material is needed for.</summary>
        public static string GetDescription(FootWishlistItem item) => Loc.Format($"{FootEngineering.GetGear(item.Gear)?.Name ?? item.Gear} grade {item.Grade}");
        #endregion
    }
}
