using Newtonsoft.Json.Linq;
using ODEliteTracker.Extensions;

namespace ODEliteTracker.Services
{
    /// <summary>
    /// Where the commander is and the ship they are in. EDSM needs these with every event, as most events don't have them.
    /// </summary>
    internal sealed class EdsmGameState
    {
        private JToken? _systemAddress;
        private string? _systemName;
        private JArray? _systemCoordinates;
        private JToken? _marketId;
        private string? _stationName;
        private long? _shipId;

        public void Update(JObject raw, bool onCrew)
        {
            switch (raw.Value<string>("event"))
            {
                case "LoadGame":
                // A remote crew has the captain's location, ours is in the next Location event
                case "JoinACrew":
                case "QuitACrew":
                    ClearSystem();
                    ClearStation();
                    break;

                case "Location":
                case "FSDJump":
                case "CarrierJump":
                case "Docked":
                    var system = raw.Value<string>("StarSystem");
                    _marketId = raw["MarketID"];
                    _stationName = raw.Value<string>("StationName");

                    // Arena, not a real system
                    if (system is "ProvingGround" or "CQC")
                    {
                        ClearSystem();
                        break;
                    }

                    // Docked has no coordinates, so they can't be kept if the system is different
                    if (system != _systemName)
                        _systemCoordinates = null;

                    _systemAddress = raw["SystemAddress"];
                    _systemName = system;
                    if (raw["StarPos"] is JArray { Count: 3 } position)
                        _systemCoordinates = position;
                    break;

                case "Undocked":
                    ClearStation();
                    break;

                case "Loadout" when !onCrew:
                case "ShipyardSwap" when !onCrew:
                case "SetUserShipName" when !onCrew:
                    _shipId = raw["ShipID"].GetLong();
                    break;

                // The new ship's ID is in the Loadout event that follows
                case "ShipyardBuy":
                    _shipId = null;
                    break;
            }
        }

        private void ClearSystem()
        {
            _systemAddress = null;
            _systemName = null;
            _systemCoordinates = null;
        }

        private void ClearStation()
        {
            _marketId = null;
            _stationName = null;
        }

        /// <summary>A copy of the event with the state added.</summary>
        public JObject AddTo(JObject raw)
        {
            var evt = (JObject)raw.DeepClone();
            evt["_systemAddress"] = _systemAddress?.DeepClone();
            evt["_systemName"] = _systemName;
            evt["_systemCoordinates"] = _systemCoordinates?.DeepClone();
            evt["_marketId"] = _marketId?.DeepClone();
            evt["_stationName"] = _stationName;
            evt["_shipId"] = _shipId;
            return evt;
        }
    }
}
