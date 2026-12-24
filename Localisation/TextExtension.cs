using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace ODEliteTracker.Localisation
{
    /// <summary>Shows text in the user's language, and keeps up when it changes: Text="{loc:Text 'Carto Data'}"</summary>
    [MarkupExtensionReturnType(typeof(object))]
    public sealed class TextExtension(string english) : MarkupExtension
    {
        [ConstructorArgument("english")]
        public string English { get; } = english;

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            var target = serviceProvider.GetService(typeof(IProvideValueTarget)) as IProvideValueTarget;

            // Inside a template, where it is asked again for each control made from it
            if (target?.TargetObject?.GetType().FullName == "System.Windows.SharedDp")
                return this;

            if (target?.TargetObject is not Setter && target?.TargetProperty is not DependencyProperty)
                return Loc.Get(English);

            var binding = new Binding(nameof(LocalisedText.Value))
            {
                Source = Loc.GetLive(English),
                Mode = BindingMode.OneWay,
            };
            return target.TargetObject is Setter ? binding : binding.ProvideValue(serviceProvider);
        }
    }
}
