using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews.Galaxy
{
    /// <summary>
    /// A row in the tree. The tree is one flat list, with each row's name moved across by its depth.
    /// </summary>
    public sealed class TreeViewBodyVM(SystemBodyVM? body, string? stars) : ODObservableObject
    {
        private const double IndentWidth = 18;

        /// <summary>Null for a barycentre.</summary>
        public SystemBodyVM? Body { get; } = body;
        public string? Stars { get; } = stars;
        public bool IsBarycentre => Body is null;
        public string BarycentreName => $"{Stars} Barycentre";

        private int depth;
        public int Depth
        {
            get => depth;
            set
            {
                if (depth == value)
                    return;
                depth = value;
                OnPropertyChanged(nameof(Depth));
                OnPropertyChanged(nameof(Indent));
            }
        }
        public double Indent => depth * IndentWidth;

        private bool isSelected;
        public bool IsSelected { get => isSelected; set { isSelected = value; OnPropertyChanged(nameof(IsSelected)); } }
    }
}
