using ODEliteTracker.Localisation;


namespace ODEliteTracker.Extensions
{
    internal static class BoolExtentions
    {
        internal static int ToInt(this bool v, int trueValue = 1, int falseValue = 0)
        {
            return v ? trueValue : falseValue;
        }
        internal static string ToYesNo(this bool v)
        {
            return v ? Loc.Get("Yes") : Loc.Get("No");
        }
    }
}