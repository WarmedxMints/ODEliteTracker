using ODEliteTracker.ViewModels.ModelViews.Exploration;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace ODEliteTracker.Controls.Exploration
{
    /// <summary>
    /// Interaction logic for OrganicCheckListControl.xaml
    /// </summary>
    public partial class OrganicCheckListControl : UserControl
    {
        //A column can't have its own binding, as it isn't part of the page
        private static readonly DependencyProperty IsMarkingProperty =
            DependencyProperty.Register("IsMarking", typeof(bool), typeof(OrganicCheckListControl), new PropertyMetadata(false, OnIsMarkingChanged));

        private static void OnIsMarkingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
            ((OrganicCheckListControl)d).MarkColumn.Visibility = e.NewValue is true ? Visibility.Visible : Visibility.Collapsed;

        public OrganicCheckListControl()
        {
            InitializeComponent();
            SetBinding(IsMarkingProperty, new Binding(nameof(ExoBioCheckListContainer.IsMarking)));
        }
    }
}