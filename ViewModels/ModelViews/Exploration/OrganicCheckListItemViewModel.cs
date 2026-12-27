using ODEliteTracker.Localisation;
using EliteJournalReader;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Exploration;
using ODMVVM.Helpers;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;

namespace ODEliteTracker.ViewModels.ModelViews.Exploration
{
    public class OrganicCheckListItemViewModel(OrganicChecklistItem model, IEnumerable<OrganicCheckListVariantViewModel> variants, Action<bool> setMarked) : ODObservableObject
    {
        public OrganicChecklistItem Model { get; } = model;
        public string CodexValue { get; } = model.SpeciesCodex;
        public string Name { get; } = model.Name;
        public ObservableCollection<OrganicCheckListVariantViewModel> Variants { get; } = new ObservableCollection<OrganicCheckListVariantViewModel>(variants);

        private OrganicScanState state;
        public OrganicScanState State
        {
            get => state;
            set
            {
                if (state != value)
                {
                    state = value;
                    OnPropertyChanged(nameof(State));
                    OnPropertyChanged(nameof(StateString));
                    OnPropertyChanged(nameof(IsFound));
                    OnPropertyChanged(nameof(CanMark));
                }
            }
        }
        public string StateString => State.GetText();

        /// <summary>Ticking it is for a find that the journals don't have</summary>
        public bool IsFound
        {
            get => State >= OrganicScanState.Marked;
            set
            {
                if (IsFound != value && CanMark)
                    setMarked(value);
            }
        }
        public bool CanMark => State is OrganicScanState.None or OrganicScanState.Marked;
        private bool isAvailableInRegion = true;
        public bool IsAvailableInRegion
        {
            get => isAvailableInRegion;
            set
            {
                if (isAvailableInRegion != value)
                {
                    isAvailableInRegion = value;
                    OnPropertyChanged();
                }
            }
        }

        private int variantCount;
        public int VariantCount
        {
            get => variantCount;
            set
            {
                if (variantCount != value)
                {
                    variantCount = value;
                    OnPropertyChanged(nameof(VariantCount));
                }
            }
        }

        private int totalVariants;
        public int TotalVariants
        {
            get => totalVariants;
            set
            {
                totalVariants = value;
                OnPropertyChanged(nameof(TotalVariants));
            }
        }

        public void AddVariantSorted(OrganicCheckListVariantViewModel newVariant)
        {
            int index = 0;
            while (index < Variants.Count &&
                   string.Compare(Variants[index].LocalName, newVariant.LocalName, StringComparison.Ordinal) < 0)
            {
                index++;
            }
            Variants.Insert(index, newVariant);
        }

        public void RefreshForRegion(GalacticRegions region)
        {
            if (region == GalacticRegions.Unknown)
            {
                IsAvailableInRegion = true;

                var maxState = OrganicScanState.Unavailable;
                foreach (var s in Model.Region.Values)
                {
                    if (s > maxState)
                        maxState = s;
                }
                State = maxState;

                int discoveredVariants = 0;
                int totalVariants = 0;

                foreach (var vVm in Variants)
                {
                    var best = OrganicScanState.Unavailable;
                    foreach (var list in Model.Variants.Values)
                    {
                        foreach (var v in list)
                        {
                            if (v.LocalName == vVm.LocalName && v.State > best)
                                best = v.State;
                        }
                    }

                    vVm.State = best;
                    vVm.IsVisible = best > OrganicScanState.Unavailable;

                    if (vVm.IsVisible)
                    {
                        totalVariants++;
                        if (best >= OrganicScanState.Marked)
                            discoveredVariants++;
                    }
                }

                VariantCount = discoveredVariants;
                TotalVariants = totalVariants;
                return;
            }

            if (Model.Region.TryGetValue(region, out var state))
            {
                IsAvailableInRegion = state > OrganicScanState.Unavailable;
                State = state;

                Model.Variants.TryGetValue(region, out var regionVariants);
                int discoveredVariants = 0;
                int totalVariants = regionVariants?.Count ?? 0;

                foreach (var vVm in Variants)
                {
                    var match = regionVariants?.FirstOrDefault(v => v.LocalName == vVm.LocalName);
                    if (match != null)
                    {
                        vVm.State = match.State;
                        vVm.IsVisible = true;
                        if (match.State >= OrganicScanState.Marked)
                            discoveredVariants++;
                        continue;
                    }
                    vVm.State = OrganicScanState.Unavailable;
                    vVm.IsVisible = false;
                }


                VariantCount = discoveredVariants;
                TotalVariants = totalVariants;
                return;
            }

            IsAvailableInRegion = false;
            State = OrganicScanState.Unavailable;

            foreach (var vVm in Variants)
            {
                vVm.State = OrganicScanState.Unavailable;
                vVm.IsVisible = false;
            }
        }
    }
}