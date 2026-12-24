using EliteJournalReader;
using EliteJournalReader.Events;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Localisation;
using ODEliteTracker.Models.EDSY;
using ODMVVM.Helpers;
using ODMVVM.Helpers.ShipModules;
using System.Diagnostics.CodeAnalysis;

namespace ODEliteTracker.Models.Ship
{

    public record ShipStatsInfo(double BaseMass,
                                double Fuelmul,
                                double FuelPower,
                                double FuelReserve,
                                double MaxfuelPerJump,
                                double OptimalMass,
                                double GFSDRangeBoost,
                                double SuperChargeMultipler,
                                int InjectionMultipler,
                                int TankSize);
    public sealed partial class ShipInfo
    {
        private ShipStatsInfo? shipStatsInfo;
        public List<EDModule> Modules { get; private set; }
        public int ShipId { get; private set; }
        public string Name { get; private set; }
        public string Ident { get; private set; }
        public int CargoCapacity { get; private set; }
        public EDModule FrameShiftDrive { get; private set; }
        public EDModule MainTank { get; private set; }
        public IEnumerable<EDModule>? AdditionalTanks { get; private set; }
        public EDModule? FSDBooster { get; private set; }
        public double UnladenMass { get; private set; }
        public double FuelReserve;
        public int InjectionMultipler = 1;
        private LoadoutEvent.LoadoutEventArgs loadout;
        private double currentFuel;
        public double CurrentFuel
        {
            get
            {
                if (this.currentFuel <= 0)
                {
                    return shipStatsInfo?.TankSize ?? FuelTankInfomation.GetFuelTankSize(MainTank.Item);
                }
                return currentFuel;
            }
            set => currentFuel = value;
        }
        private double reserveFuel;

        public double ReserveFuel
        {
            get
            {
                if (reserveFuel <= 0)
                {
                    return FuelReserve;
                }
                return reserveFuel;
            }
            set => reserveFuel = value;
        }

        public ShipInfo(LoadoutEvent.LoadoutEventArgs loadout)
        {
            Size = EliteHelpers.GetShipSize(loadout.Ship);
            Update(loadout);
        }

        public JObject ShipJson { get; set; }
        public List<ShipCargo> Cargo { get; set; } = [];
        public int CurrentCargoCount { get; set; }
        public ShipSize Size { get; }
        public bool OverchargedBoost => FrameShiftDrive.Item.EndsWith("overchargebooster_mkii", StringComparison.InvariantCultureIgnoreCase);
        public string CurrentJumpRangeString => CalcJumpRangeString(CurrentJumpRange);
        public double CurrentJumpRange => CalcJumpRangeSetCargo(0);
        public double CurrentBoostValue { get; set; } = 1;
        public double JumpRangeFullTank
        {
            get
            {
                if (shipStatsInfo == null)
                {
                    return 0;
                }
                return CalcJumpRange(shipStatsInfo, shipStatsInfo.FuelReserve + shipStatsInfo.TankSize, 0);
            }
        }
        /// <summary>The full tank range if the drive's optimal mass was this many times the standard one, or 0 if the drive isn't known.</summary>
        public double GetJumpRangeFullTank(double optimalMassMultiplier)
        {
            if (shipStatsInfo is not { } stats || FrameShiftDriveIno.GetFsd(FrameShiftDrive.Item) is not { } drive)
                return 0;

            return CalcJumpRange(stats with { OptimalMass = drive.OptMass * optimalMassMultiplier }, stats.FuelReserve + stats.TankSize, 0);
        }
        public string ShipType => EliteHelpers.ConvertShipName(loadout.Ship);
        public string ShipTypeFDEVName => loadout.Ship;
        public bool HasScoop => Modules.FirstOrDefault(x => x.Item.StartsWith("Int_FuelScoop", StringComparison.InvariantCultureIgnoreCase)) != null;

        [MemberNotNull(nameof(loadout), nameof(Modules), nameof(Name), nameof(Ident), nameof(ShipJson), nameof(FrameShiftDrive), nameof(MainTank))]
        internal void Update(LoadoutEvent.LoadoutEventArgs loadout)
        {
            this.loadout = loadout;
            ShipId = loadout.ShipID;
            Name = string.IsNullOrEmpty(loadout.ShipName.Trim()) ? EliteHelpers.ConvertShipName(loadout.Ship) : loadout.ShipName.Trim();
            Ident = loadout.ShipIdent;
            CargoCapacity = loadout.CargoCapacity;
            UnladenMass = loadout.UnladenMass;
            FuelReserve = loadout.FuelCapacity.Reserve;
            ShipJson = (JObject)loadout.OriginalEvent.DeepClone();
            SetModules([.. loadout.Modules]);
        }

        [MemberNotNull(nameof(Modules), nameof(FrameShiftDrive), nameof(MainTank))]
        private void SetModules(List<EDModule> modules)
        {
            Modules = modules;
            //A core slot can be empty for a moment in outfitting, so keep the last one until it is filled
            FrameShiftDrive = FindModule("FrameShiftDrive") ?? FrameShiftDrive ?? throw new InvalidOperationException("Ship has no frame shift drive");
            MainTank = FindModule("FuelTank") ?? MainTank ?? throw new InvalidOperationException("Ship has no fuel tank");
            AdditionalTanks = [.. modules.Where(x => x.Slot != "FuelTank" && x.Item.StartsWith("int_fueltank", StringComparison.OrdinalIgnoreCase))];
            //A booster that is switched off adds nothing
            FSDBooster = modules.FirstOrDefault(x => x.On && x.Item.StartsWith("int_guardianfsdbooster", StringComparison.OrdinalIgnoreCase));
            shipStatsInfo = GetStats().Item1;
        }

        private EDModule? FindModule(string slot) => Modules.FirstOrDefault(x => string.Equals(x.Slot, slot, StringComparison.OrdinalIgnoreCase));

        internal void OpenShipyard(ShipyardWebSite shipyardPreference) => OpenShipyard(shipyardPreference, ShipJson, Name);

        /// <param name="loadout">As the journal has it.</param>
        internal static void OpenShipyard(ShipyardWebSite site, JObject loadout, string name)
        {
            var uri = GetShipyardUrl(site, loadout, name);

            if (string.IsNullOrEmpty(uri))
                return;

            ODMVVM.Helpers.OperatingSystem.OpenUrl(uri);
        }

        internal static string GetShipyardUrl(ShipyardWebSite site, JObject loadout, string name)
        {
            string uri = string.Empty;
            switch (site)
            {
                case ShipyardWebSite.EDSY:
                    uri = "https://edsy.org/" + "#/I=" + loadout.ToString().Utf8GZipBase64UriEscape();
                    break;
                case ShipyardWebSite.Coriolis:
                    uri = $"https://coriolis.io/import?data={loadout.ToString().GZipBase64EscapeUri()}&bn={Uri.EscapeDataString(name)}";
                    break;
            }

            return uri;
        }

        internal string GetSelf()
        {
            var ignoreNull = new JsonSerializerSettings()
            {
                NullValueHandling = NullValueHandling.Ignore,
                DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate
            };
            var self = new EdsySelf();

            var data = ShipJson.ToObject<Data>();

            self.Data = data;

            var ret = JsonConvert.SerializeObject(self, ignoreNull);

            return ret ?? string.Empty;
        }

        internal double CalcJumpRangeSetCargo(int cargo)
        {
            if (shipStatsInfo == null)
            {
                shipStatsInfo = GetStats().Item1;
            }

            if (shipStatsInfo == null)
                return 0d;
            var fuel = ReserveFuel + CurrentFuel;
            return CalcJumpRange(shipStatsInfo, fuel, cargo);
        }

        internal double JumpRangeLaden()
        {
            if (shipStatsInfo == null)
            {
                shipStatsInfo = GetStats().Item1;
            }

            if (shipStatsInfo == null)
                return 0d;

            var fuel = CurrentFuel + FuelReserve;
            return CalcJumpRange(shipStatsInfo, fuel, CurrentCargoCount) * CurrentBoostValue;
        }
        internal double CalcJumpRangeCurrentCargo()
        {
            if (shipStatsInfo == null)
            {
                shipStatsInfo = GetStats().Item1;
            }

            if (shipStatsInfo == null)
                return 0d;
            var liveReserve = ReserveFuel > 0 ? ReserveFuel : FuelReserve;
            var fuel = CurrentFuel + liveReserve;
            return CalcJumpRange(shipStatsInfo, fuel, CurrentCargoCount) * CurrentBoostValue;
        }

        internal static string CalcJumpRangeString(double jumpRange) => $"{jumpRange:N2} ly";

        internal (ShipStatsInfo?, string) GetStats()
        {
            //See if we have data for the FSD
            var fsdData = FrameShiftDriveIno.GetFsd(FrameShiftDrive.Item);

            if (fsdData == null)
                return (null, Loc.Get("Data for FSD missing"));

            var (optimalMass, maxFuelPerJump) = GetEngineeredFsdValues(fsdData);
            var mk2Fsd = OverchargedBoost;
            var superchargeMultipler = mk2Fsd ? 6 : 4;
            InjectionMultipler = mk2Fsd ? 2 : 1;
            var rangeBoost = 0d;

            if (FSDBooster != null)
            {
                rangeBoost = GuardianFSDBoosterInfo.GetBoostValue(FSDBooster.Item);
            }
            var baseMass = (UnladenMass + FuelReserve);

            var totalFuelCapacity = FuelTankInfomation.GetFuelTankSize(MainTank.Item);
            totalFuelCapacity += AdditionalTanks?.Sum(x => FuelTankInfomation.GetFuelTankSize(x.Item)) ?? 0;

            var stats = new ShipStatsInfo(baseMass,
                                           fsdData.FuelMul,
                                           fsdData.FuelPower,
                                           FuelReserve,
                                           maxFuelPerJump,
                                           optimalMass,
                                           rangeBoost,
                                           superchargeMultipler,
                                           InjectionMultipler,
                                           totalFuelCapacity);
            return (stats, "Ok");
        }

        public double CalcTotalRange()
        {
            if (shipStatsInfo == null)
                return 0;

            double fuelRemaining = shipStatsInfo.TankSize + shipStatsInfo.FuelReserve;
            double totalRange = 0d;
            //Add boosted range
            if (CurrentBoostValue > 1)
            {
                var fuelForJump = Math.Min(fuelRemaining, shipStatsInfo.MaxfuelPerJump);
                totalRange += CalcJumpRange(shipStatsInfo, fuelRemaining, CurrentCargoCount) * CurrentBoostValue;
                fuelRemaining -= fuelForJump;
            }
            while (fuelRemaining > 1e-6)
            {
                var fuelForJump = Math.Min(fuelRemaining, shipStatsInfo.MaxfuelPerJump);
                totalRange += CalcJumpRange(shipStatsInfo, fuelRemaining, CurrentCargoCount);
                fuelRemaining -= fuelForJump;
            }
            return totalRange;
        }

        private double CalcJumpRange(ShipStatsInfo info, double fuel, int cargo)
        {
            double totalMass = UnladenMass + fuel + cargo;
            double fuelForJump = Math.Min(fuel, info.MaxfuelPerJump);

            var range = (Math.Pow(fuelForJump / info.Fuelmul, 1.0d / info.FuelPower) * info.OptimalMass / totalMass) + info.GFSDRangeBoost;

            return range;
        }
        private (double OptimalMass, double MaxFuelPerJump) GetEngineeredFsdValues(ModuleInfo fsdData)
        {
            double optMass = fsdData.OptMass;
            double maxFuel = fsdData.MaxFuelPerJump;

            if (FrameShiftDrive?.Engineering?.Modifiers == null)
                return (optMass, maxFuel);

            foreach (var modification in FrameShiftDrive.Engineering.Modifiers)
            {
                if (modification.Label == "FSDOptimalMass")
                {
                    optMass = modification.Value;
                }
                else if (modification.Label == "MaxFuelPerJump")
                {
                    maxFuel = modification.Value;
                }
            }

            return (optMass, maxFuel);
        }

        internal bool UpdateFromStatus(StatusFileEvent status)
        {
            if (!status.Flags.HasFlag(StatusFlags.InMainShip) || status.Fuel == null)
                return false;

            var ret = false;

            if (CurrentFuel != status.Fuel.FuelMain)
            {
                CurrentFuel = status.Fuel.FuelMain;
                ret = true;
            }

            if (ReserveFuel != status.Fuel.FuelReservoir)
            {
                ReserveFuel = status.Fuel.FuelReservoir;
                ret = true;
            }

            if (CurrentCargoCount != status.Cargo)
            {
                CurrentCargoCount = status.Cargo;
                ret = true;
            }

            return ret;
        }

        internal void UpdateCurrentBoost(JetConeBoostEvent.JetConeBoostEventArgs jetConeBoost)
        {
            CurrentBoostValue = jetConeBoost.BoostValue;
        }

        internal bool ProcessSynth(SynthesisEvent.SynthesisEventArgs synthesisEventArgs)
        {
            if (!synthesisEventArgs.Name.StartsWith("FSD", StringComparison.InvariantCultureIgnoreCase))
                return false;
            if (string.Equals("FSD Basic", synthesisEventArgs.Name, StringComparison.InvariantCultureIgnoreCase))
            {
                CurrentBoostValue = 1.25 * InjectionMultipler;
                return true;
            }
            if (string.Equals("FSD Standard", synthesisEventArgs.Name, StringComparison.InvariantCultureIgnoreCase))
            {
                CurrentBoostValue = 1.5 * InjectionMultipler;
                return true;
            }
            if (string.Equals("FSD Premium", synthesisEventArgs.Name, StringComparison.InvariantCultureIgnoreCase))
            {
                CurrentBoostValue = 2 * InjectionMultipler;
                return true;
            }
            return false;
        }
    }
}