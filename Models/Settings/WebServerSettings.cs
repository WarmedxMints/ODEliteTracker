namespace ODEliteTracker.Models.Settings
{
    public sealed class WebServerSettings
    {
        public const int DefaultPort = 5150;

        /// <summary>Web server is off unless the user turns it on.</summary>
        public bool Enabled { get; set; }

        /// <summary>When false the server only listens on localhost. When true it listens on all network interfaces.</summary>
        public bool AllowLan { get; set; }

        public int Port { get; set; } = DefaultPort;
    }
}
