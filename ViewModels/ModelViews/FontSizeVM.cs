using ODEliteTracker.Localisation;
using ODEliteTracker.Themes;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews
{
    /// <summary>One of the sizes of text that the app uses.</summary>
    public sealed class FontSizeVM : ODObservableObject
    {
        private readonly Func<double> getSize;

        public FontSizeVM(LocalisedText name, Func<double> getSize, Action<double> setSize)
        {
            Name = name;
            this.getSize = getSize;
            SmallerCommand = new ODRelayCommand(_ => setSize(Size - 1), _ => Size > FontSizes.Minimum);
            LargerCommand = new ODRelayCommand(_ => setSize(Size + 1), _ => Size < FontSizes.Maximum);
        }

        public LocalisedText Name { get; }
        public double Size => getSize();
        public ICommand SmallerCommand { get; }
        public ICommand LargerCommand { get; }

        public void Update() => OnPropertyChanged(nameof(Size));
    }
}
