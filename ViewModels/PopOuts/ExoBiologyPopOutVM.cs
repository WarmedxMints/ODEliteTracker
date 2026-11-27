using EliteJournalReader;
using NLog.Targets;
using ODEliteTracker.Stores;
using ODEliteTracker.ViewModels.ModelViews.Exploration;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODMVVM.SharedInstance;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;

namespace ODEliteTracker.ViewModels.PopOuts
{
    public sealed class ExoBiologyPopOutVM : PopOutViewModel
    {
        private readonly InstanceLease<ExplorationViewContainer> containerLeaser;
        private readonly SettingsStore settings;

        public ExoBiologyPopOutVM(ISharedInstancePool pool, SettingsStore settings)
        {
            this.settings = settings;
            containerLeaser = pool.Acquire<ExplorationViewContainer>();
            ViewContainer = containerLeaser.Instance;
            ViewContainer.Initialise();

            ViewContainer.CurrentSystemChanged.Subscribe(ContainerCurrentSystemChanged);
            ViewContainer.ChangeSelectedBody.Subscribe(ChangeSelected);
            ContainerCurrentSystemChanged(ViewContainer, ViewContainer.CurrentSystem);
        }

        protected override void Dispose()
        {
            ViewContainer.CurrentSystemChanged.Unsubscribe(ContainerCurrentSystemChanged);
            ViewContainer.ChangeSelectedBody.Unsubscribe(ChangeSelected);
            containerLeaser.Dispose();
        }

        public override string Name => "Exobiology Overlay";
        public override bool IsLive => ViewContainer.IsLive;
        public override Uri TitleBarIcon => new("/Assets/Exploration/NotificationIcons/exobtn.png", UriKind.Relative);

        public ExplorationViewContainer ViewContainer { get; }
        private CollectionViewSource? bodiesViewSource;
        public CollectionViewSource? BodiesViewSource
        {
            get => bodiesViewSource;
            set
            {
                bodiesViewSource = value;
                OnPropertyChanged(nameof(BodiesViewSource));
            }
        }

        private CollectionViewSource? sortedGenar;
        public CollectionViewSource? SortedGenar
        {
            get => sortedGenar;
            set
            {
                sortedGenar = value;
                OnPropertyChanged(nameof(SortedGenar));
            }
        }
       
        private SystemBodyVM? selectedBody;
        public SystemBodyVM? SelectedBody
        {
            get => selectedBody;
            set
            {
                if (selectedBody == value)
                    return;
                selectedBody = value;
                SetupGenarView();
                OnPropertyChanged(nameof(SelectedBody));
            }
        }

        private void ContainerCurrentSystemChanged(object? sender, StarSystemVM? e)
        {
            BodiesViewSource = null;
            SortedGenar = null;

            if (e == null)
            {                
                return;
            }

            var cvs = new CollectionViewSource()
            {
                Source = e.Bodies
            };

            cvs.LiveFilteringProperties.Add(nameof(SystemBodyVM.BiologicalSignals));
            cvs.LiveSortingProperties.Add(nameof(SystemBodyVM.BodyID));
            cvs.Filter += BodiesFilter;
            cvs.IsLiveFilteringRequested = true;
            cvs.IsLiveSortingRequested = true;
            BodiesViewSource = cvs;
            BodiesViewSource.View.MoveCurrentToFirst();
            SelectedBody = BodiesViewSource.View.CurrentItem as SystemBodyVM;

            SetupGenarView();
        }

        private void ChangeSelected(object? sender, SystemBodyVM e)
        {
            var foundBody = BodiesViewSource?.View?
                            .OfType<SystemBodyVM>()
                        .FirstOrDefault(body => body.BodyID == e.BodyID);

            if (foundBody != null)
            {
                SelectedBody = foundBody;
            }
        }

        private void SetupGenarView()
        {
            if (SelectedBody == null)
            {
                return;
            }

            var genar = new CollectionViewSource()
            {
                Source = SelectedBody.OrganicScanItems
            };

            genar.LiveFilteringProperties.Add(new(nameof(OrganicScanItemViewModel.Filter)));
            genar.LiveSortingProperties.Add(new(nameof(OrganicScanItemViewModel.EnglishName)));
            genar.IsLiveSortingRequested = true;
            genar.IsLiveFilteringRequested = true;
            SortedGenar = genar;
        }

        private void BodiesFilter(object sender, FilterEventArgs e)
        {
            if (e.Item is not SystemBodyVM vm)
            {
                e.Accepted = false;
                return;
            }

            e.Accepted = vm.BiologicalSignals > 0;
        }

        private void BioFilter(object sender, FilterEventArgs e)
        {
            if (e.Item is not OrganicScanItemViewModel vm)
            {
                e.Accepted = false;
                return;
            }
            e.Accepted = !vm.Filter;
        }
    }
}
