using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;

namespace ODEliteTracker.Models.CustomClasses
{
    public sealed class ODObservableCollection<T> : ObservableCollection<T>
    {
        public void RaiseCollectionChanged()
        {
            if (Application.Current.Dispatcher.CheckAccess())
            {
                OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
                return;
            }

            Application.Current.Dispatcher.Invoke(() => OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset)));
        }
    }
}
