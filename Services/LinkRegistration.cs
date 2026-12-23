using Microsoft.Win32;
using NLog;
using ODEliteTracker.Models.Engineering;
using ODEliteTracker.Stores;
using System.IO;
using System.Security;

namespace ODEliteTracker.Services
{
    /// <summary>
    /// Tells Windows to open odet links with this copy of the app, if the user wants it to.
    /// </summary>
    public static class LinkRegistration
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        private const string KeyPath = $@"Software\Classes\{BuildLink.Scheme}";

        /// <summary>Changes the user's choice, which is left as it was if Windows didn't allow it.</summary>
        public static bool Set(SettingsStore settings, bool open)
        {
            if (!(open ? Register() : Remove()))
                return false;

            settings.EngineeringViewSettings.OpenBuildLinks = open;
            return true;
        }

        /// <summary>Done each time the app starts, as the portable version has no installer and can be moved.</summary>
        /// <returns>False if Windows didn't allow it.</returns>
        public static bool Register()
        {
            if (Environment.ProcessPath is not { } exe)
                return false;

            try
            {
                //Only for this Windows user, which doesn't need administrator rights
                using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
                Set(key, null, "URL:OD Elite Tracker");
                Set(key, "URL Protocol", string.Empty);

                using var icon = key.CreateSubKey("DefaultIcon");
                Set(icon, null, $"\"{exe}\",0");

                using var command = key.CreateSubKey(@"shell\open\command");
                Set(command, null, $"\"{exe}\" \"%1\"");
                return true;
            }
            catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException)
            {
                //Everything else still works without links
                logger.Warn(e, "Could not register odet links");
                return false;
            }
        }

        /// <returns>False if Windows didn't allow it.</returns>
        public static bool Remove()
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(KeyPath, false);
                return true;
            }
            catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException)
            {
                logger.Warn(e, "Could not remove odet links");
                return false;
            }
        }

        private static void Set(RegistryKey key, string? name, string value)
        {
            if (key.GetValue(name) as string != value)
                key.SetValue(name, value);
        }
    }
}
