using ODEliteTracker.Localisation;
using ODMVVM.Navigation.Controls;
using System.Windows;

namespace ODEliteTracker.Controls.Navigation
{
    public static class NavigationButtonExtensions
    {
        /// <summary>The buttons last as long as the app, so their text has to follow the language.</summary>
        public static T WithText<T>(this T button, LocalisedText text, bool hasToolTip = true) where T : ODSideBarButton
        {
            button.SetBinding(ODSideBarButton.LabelProperty, text.CreateBinding());
            if (hasToolTip)
                button.SetBinding(FrameworkElement.ToolTipProperty, text.CreateBinding());
            return button;
        }
    }
}
