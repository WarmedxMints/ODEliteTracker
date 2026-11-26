using EliteJournalReader.Events;
using ODEliteTracker.Models.CustomClasses;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.Galaxy
{
    public sealed class TreeViewBodyVM(SystemBodyVM body) : ODObservableObject
    {
        public TreeViewBodyVM? Parent;
        public SystemBodyVM Body { get; } = body;
        public int BodyID => Body.BodyID;
        public ODObservableCollection<TreeViewBodyVM> Children { get; set; } = [];
        private bool isSelected;
        public bool IsSelected { get => isSelected; set { isSelected = value; OnPropertyChanged(nameof(IsSelected)); } }

        internal TreeViewBodyVM? FindParent(TreeViewBodyVM body)
        {
            if (body.Body.Parents.Count == 0 || !body.Body.Parents.Any(x => x.Type != ParentType.Null))
                return null;

            var firstParent = body.Body.Parents.First(x => x.Type != ParentType.Null);

            if (firstParent.BodyID == BodyID)
                return this;

            var child = Children.FirstOrDefault(x => firstParent.BodyID == x.BodyID);

            if (child != null)
                return child;

            foreach (var item in Children)
            {
                var found = item.FindParent(body);

                if (found != null)
                    return found;
            }

            return null;
        }

        internal bool CheckIfChild(uint bodyId)
        {
            return Body.Parents?.FirstOrDefault(x => x.Type != ParentType.Null && x.BodyID == bodyId) != null;
        }

        internal bool HasNonNullParents()
        {
            return Body.Parents?.Any(x => x.Type != ParentType.Null) ?? true;
        }

        internal TreeViewBodyVM? FindBody(SystemBodyVM e)
        {
            if (BodyID == e.BodyID)
            {
                return this;
            }

            foreach (var child in Children)
            {
                var found = child.FindBody(e);

                if (found != null)
                    return found;
            }

            return null;
        }

        internal List<TreeViewBodyVM> GetPath()
        {
            var path = new List<TreeViewBodyVM>();
            var current = this;

            while (current != null)
            {
                path.Add(current);
                current = current.Parent;
            }

            path.Reverse();
            return path;
        }
    }
}
