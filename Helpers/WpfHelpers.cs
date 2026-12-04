using System.IO;

namespace ODEliteTracker.Helpers
{
    internal static class WpfHelpers
    {
        internal static string? LoadWpfResourceAsBase64(string relativeResourcePath)
        {
            try
            {
                string cleanPath = relativeResourcePath.TrimStart('/');
                var uri = new Uri($"pack://application:,,,/{cleanPath}", UriKind.Absolute);

                var resourceInfo = System.Windows.Application.GetResourceStream(uri);
                if (resourceInfo == null)
                    return null;

                using var ms = new MemoryStream();
                resourceInfo.Stream.CopyTo(ms);
                return Convert.ToBase64String(ms.ToArray());
            }
            catch
            {
                return null;
            }
        }
    }
}
