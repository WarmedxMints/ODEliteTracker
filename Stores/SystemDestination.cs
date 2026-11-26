using EliteJournalReader.Events;

namespace ODEliteTracker.Stores
{
    public record SystemDestination(string System, uint Body, string Name)
    {
        public SystemDestination(Destination dest) : this(dest.System, dest.Body, dest.Name) { }
        public static bool operator ==(SystemDestination? sysDest, Destination dest)
        {
            if (sysDest == null)
                return false;
            return string.Equals(sysDest.System, dest.System)
                && string.Equals(sysDest.Name, dest.Name)
                && sysDest.Body == dest.Body;
        }

        public static bool operator ==(Destination dest, SystemDestination? sysDest)
        {
            if (sysDest == null)
                return false;
            return sysDest == dest;
        }

        public static bool operator !=(SystemDestination? sysDest, Destination dest)
        {
            return !(sysDest == dest);
        }
        public static bool operator !=(Destination dest, SystemDestination? sysDest)
        {
            return !(sysDest == dest);
        }
    }
}
