using ODMVVM.Docking;

namespace ODEliteTracker.Models.Galaxy
{
    /// <summary>The pad we have been given to dock at.</summary>
    public sealed record AssignedPad(string StationName, int Number, PadLayout Layout, PadSize Size);
}
