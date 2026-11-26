using ODEliteTracker.Models;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODMVVM.Events;

namespace ODEliteTracker.ViewModels.Interfaces
{
    public interface IExplorationView
    {
        ODEventHandler<SystemBodyVM> ChangeSelectedBody { get; set; }
        ODEventHandler<TreeViewBodyVM> ChangedTvSelectedBody { get; set; }
        SystemBodyVM? SelectedBody { get; set; }
        BodyInfoDisplay BodyDisplayOptions { get; set; }
        ExplorationViewSettings ViewSettings { get; }
        public void SetSelectedBody(SystemBodyVM e);
        public void SetSelectedBody(TreeViewBodyVM e);
    }
}
