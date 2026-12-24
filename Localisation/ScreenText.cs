using System.Collections.Concurrent;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace ODEliteTracker.Localisation
{
    /// <summary>
    /// {loc:Text} follows the language by itself. Text made by code, or by a converter, is only read when its view opens,
    /// so this has everything that is open read it again.
    /// </summary>
    internal static class ScreenText
    {
        private static readonly ConcurrentDictionary<Type, DependencyProperty[]> textProperties = new();

        public static void Refresh()
        {
            if (Application.Current is not { } app)
                return;

            var seen = new HashSet<DependencyObject>();
            var toDo = new Stack<DependencyObject>(app.Windows.Cast<Window>());

            while (toDo.TryPop(out var item))
            {
                if (!seen.Add(item))
                    continue;

                foreach (var property in textProperties.GetOrAdd(item.GetType(), FindTextProperties))
                    BindingOperations.GetBindingExpressionBase(item, property)?.UpdateTarget();

                // The list of a combo box stays in memory once it has been opened, and so do tabs
                if (item is Popup { Child: { } child })
                    toDo.Push(child);

                foreach (var next in LogicalTreeHelper.GetChildren(item).OfType<DependencyObject>())
                    toDo.Push(next);

                if (item is Visual or Visual3D)
                {
                    for (var i = 0; i < VisualTreeHelper.GetChildrenCount(item); i++)
                        toDo.Push(VisualTreeHelper.GetChild(item, i));
                }
            }
        }

        private static DependencyProperty[] FindTextProperties(Type type)
        {
            // What the user has typed or chosen isn't ours to change
            if (typeof(TextBoxBase).IsAssignableFrom(type))
                return [FrameworkElement.ToolTipProperty];

            return [.. type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
                           .Where(x => x.FieldType == typeof(DependencyProperty))
                           .Select(x => x.GetValue(null))
                           .OfType<DependencyProperty>()
                           .Where(x => (x.PropertyType == typeof(string) || x.PropertyType == typeof(object))
                                       && x != FrameworkElement.DataContextProperty
                                       && x != FrameworkElement.TagProperty
                                       && x != Selector.SelectedItemProperty
                                       && x != Selector.SelectedValueProperty
                                       && x != ComboBox.TextProperty
                                       && x != ButtonBase.CommandParameterProperty
                                       && x != MenuItem.CommandParameterProperty)
                           .Distinct()];
        }
    }
}
