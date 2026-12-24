using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace ODEliteTracker.Localisation
{
    /// <summary>Puts a value into text of the user's language: {Binding Count, Converter={loc:Format 'Systems ({0})'}}</summary>
    public sealed class FormatExtension(string english) : MarkupExtension, IValueConverter
    {
        [ConstructorArgument("english")]
        public string English { get; } = english;

        public override object ProvideValue(IServiceProvider serviceProvider) => this;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => Loc.Format(System.Runtime.CompilerServices.FormattableStringFactory.Create(English, value));

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
