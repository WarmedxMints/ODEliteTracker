using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Extensions;
using ODEliteTracker.Models.CustomClasses;
using ODEliteTracker.Models.Galaxy;
using ODExobiology;

namespace ODEliteTracker.Models.Exploration
{
    public sealed class OrganicScanItem
    {
        /// <summary>The genus of an item for a signal nothing was predicted for</summary>
        public const string NotPredictedCodex = "NotPredicted";

        public SystemBody Body { get; }
        public OrganicInfo? Info { get; set; }
        public DateTime ScanTime { get; set; }
        public OrganicScanStage ScanStage { get; set; }
        public DataState DataState { get; set; }
        public string GenusCodex { get; set; }
        public string GenusLocalised { get; set; }
        public string GenusEnglish { get; set; }
        public string SpeciesCodex { get; set; }
        public string SpeciesLocalised { get; set; }
        public string SpeciesEnglish { get; set; }
        public SnapshotList<OrganicVariant> Variants { get; set; } = [];
        public bool IsNewSpecies { get; set; }
        public bool WasLogged { get; set; }
        public bool IsDssConfirmed { get; set; }
        public int Value => Info is null ? 0 : Info.Value;
        public int Bonus
        {
            get
            {
                if (Info is null)
                    return 0;

                if (ScanTime <= PatchDates.Type11PatchDate)
                    return Body.WasMapped ? 0 : ScanTime < OrganicValues.NewPriceDate ? Info.Value : Info.Value * 4;

                return WasLogged ? 0 : ScanTime < OrganicValues.NewPriceDate ? Info.Value : Info.Value * 4;
            }
        }
        /// <summary>A long, as adding up ints gives an int, and an expedition can be worth more than one of those can hold.</summary>
        public long TotalValue => Info is null ? 0 : (long)Info.Value + Bonus;
        public SnapshotList<OrganicScanDetails> ScanLocations { get; } = [];
        public ScanNotificationState NotificationState { get; set; }
        /// <summary>Sampled, and nobody had logged it before. Until it is sampled that isn't known</summary>
        public bool IsFirstLogged => ScanStage > OrganicScanStage.Codex && !WasLogged;
        /// <summary>None of its colours go with the star lighting the body, only with another star it orbits. Hardly any of these are really there</summary>
        public bool IsUnlikely => Variants.Count > 0 && Variants.Exists(x => x.Confirmed || x.Chance != VariantChance.Unlikely) == false;
        /// <summary>Not worth showing until the genus is known to be on the body</summary>
        public bool IsHidden => ScanStage == OrganicScanStage.Prediction && IsUnlikely;
        /// <summary>The genus is on the body, but another species of it is more likely</summary>
        public bool IsLessLikely => ScanStage != OrganicScanStage.Prediction && IsUnlikely
            && Body.OrganicScanItems?.Exists(x => x.GenusCodex == GenusCodex && x.ScanStage != OrganicScanStage.Prediction && x.IsUnlikely == false) == true;

        public OrganicScanItem(SAAGenus genus, SystemBody body, DateTime timeStamp)
        {
            Body = body;
            ScanTime = timeStamp;
            GenusCodex = genus.Genus;
            ScanStage = OrganicScanStage.DSS;
            GenusLocalised = genus.Genus_Localised;
            GenusEnglish = string.Empty;
            SpeciesCodex = SpeciesLocalised = SpeciesEnglish = string.Empty;
        }

        public OrganicScanItem(SystemBody body)
        {
            Body = body;
            GenusCodex = NotPredictedCodex;
            GenusLocalised = GenusEnglish = "Not Predicted";
            SpeciesCodex = SpeciesLocalised = SpeciesEnglish = string.Empty;
            ScanStage = OrganicScanStage.Prediction;
        }

        public OrganicScanItem(ExoPrediction pred, SystemBody body)
        {
            Body = body;
            GenusCodex = pred.GenusCodex;
            GenusLocalised = string.Empty;
            GenusEnglish = pred.GenusEnglishName;
            SpeciesCodex = pred.SpeciesCodex;
            SpeciesLocalised = string.Empty;
            SpeciesEnglish = pred.SpeciesEnglishName;
            IsNewSpecies = pred.IsNewSpecies;
            if (body.ScanState == ScanState.Dss)
                ScanStage = OrganicScanStage.MultiChoice;

            foreach (var variant in pred.Variants)
            {
                Variants.Add(new(variant));
            }
            Info = new(pred.Variants.First().EnglishName, pred.Value, pred.ColonyRange);
        }

        public OrganicScanItem(ScanOrganicEvent.ScanOrganicEventArgs e, SystemBody body, double longitude, double latitude)
        {
            Body = body;
            ScanTime = e.Timestamp;
            ScanStage = e.ScanType;
            GenusCodex = e.Genus;
            GenusLocalised = e.Genus_Localised;
            SpeciesCodex = e.Species;
            SpeciesLocalised = e.Species_Localised;
            WasLogged = e.WasLogged;
            CheckForVariant(e.Variant, e.Variant_Localised);
            ScanLocations.Add(new(ScanStage, longitude, latitude));
            Info = OrganicValues.GetOrganicInfo(SpeciesCodex, SpeciesLocalised, ScanTime);

            var names = ExoData.GetNames(e.Variant);

            if (names != null)
            {
                GenusCodex = names.GenusCodex;
                GenusEnglish = names.Genus;
                SpeciesEnglish = names.Species;
                SpeciesCodex = names.SpeciesCodex;
                if (Variants.Exists(x => x.VariantCodex == names.VariantCodex) == false)
                    Variants.Add(new OrganicVariant(names.VariantCodex, names.Variant));
                return;
            }

            GenusEnglish = string.Empty;
            SpeciesEnglish = string.Empty;
        }

        public OrganicScanItem(CodexEntryEvent.CodexEntryEventArgs e, SystemBody body)
        {
            Body = body;
            ScanTime = e.Timestamp;
            ScanStage = OrganicScanStage.Codex;
            GenusCodex = string.Empty;
            GenusLocalised = string.Empty;
            SpeciesCodex = string.Empty;
            SpeciesLocalised = string.Empty;
            CheckForVariant(e.Name, e.Name_Localised);
            WasLogged = Body.WasFootfalled;
            ScanLocations.Add(new(ScanStage, e.Longitude, e.Latitude));
            Info = OrganicValues.GetOrganicInfo(OrganicValues.GetSpeciesCodexFromVariantCodex(e.Name), e.Name, ScanTime);
            var names = ExoData.GetNames(e.Name);

            if (names != null)
            {
                GenusCodex = names.GenusCodex;
                GenusEnglish = names.Genus;
                SpeciesCodex = names.SpeciesCodex;
                SpeciesEnglish = names.Species;
                if (Variants.Exists(x => x.VariantCodex == names.VariantCodex) == false)
                    Variants.Add(new OrganicVariant(names.VariantCodex, names.Variant));
                return;
            }

            GenusEnglish = string.Empty;
            SpeciesEnglish = string.Empty;
        }

        public void UpdateFromPrediction(ExoPrediction pred)
        {
            IsNewSpecies = pred.IsNewSpecies;

            if (ScanStage > OrganicScanStage.DSS)
                return;
            if (string.IsNullOrEmpty(GenusLocalised))
                GenusLocalised = pred.GenusEnglishName;
            SpeciesCodex = pred.SpeciesCodex;
            GenusEnglish = pred.GenusEnglishName;
            SpeciesEnglish = pred.SpeciesEnglishName;

            if (string.IsNullOrEmpty(SpeciesLocalised))
                SpeciesLocalised = pred.SpeciesEnglishName;

            foreach (var variant in pred.Variants)
            {
                var known = Variants.FirstOrDefault(x => x.VariantCodex == variant.VariantCodex);

                if (known is null)
                {
                    Variants.Add(new(variant));
                }
            }
            Info = new(pred.Variants.First().EnglishName, pred.Value, pred.ColonyRange);
        }

        internal void UpdateFromDss(SAAGenus genus, DateTime timeStamp)
        {
            ScanTime = timeStamp;
            GenusCodex = genus.Genus;
            ScanStage = OrganicScanStage.DSS;
            GenusLocalised = genus.Genus_Localised;
            GenusEnglish = string.Empty;
            SpeciesCodex = SpeciesLocalised = SpeciesEnglish = string.Empty;
            Info = OrganicValues.GetOrganicInfo(genus.Genus, genus.Genus_Localised, timeStamp);
        }

        internal bool UpdateFromScan(ScanOrganicEvent.ScanOrganicEventArgs scanOrganic, double longitude, double latitude)
        {
            var names = ExoData.GetNames(scanOrganic.Variant);

            if (names != null)
            {
                GenusEnglish = names.Genus;
                SpeciesEnglish = names.Species;
                SpeciesCodex = names.SpeciesCodex;
            }

            ScanTime = scanOrganic.Timestamp;
            GenusCodex = scanOrganic.Genus;
            SpeciesCodex = scanOrganic.Species;
            GenusLocalised = scanOrganic.Genus_Localised;
            SpeciesLocalised = scanOrganic.Species_Localised;
            //Before the first sample it is only a guess from someone having walked on the body, who may not have scanned this
            if (WasLogged == false || ScanStage <= OrganicScanStage.Codex)
            {
                WasLogged = scanOrganic.WasLogged;
            }
            CheckForVariant(scanOrganic.Variant, scanOrganic.Variant_Localised);
            Info = OrganicValues.GetOrganicInfo(SpeciesCodex, SpeciesLocalised, scanOrganic.Timestamp);
            if (names == null)
            {
                Body.UpdateBioMinMaxValue();
            }
            if (ScanStage < scanOrganic.ScanType)
                ScanStage = scanOrganic.ScanType;
            //must be something we rescanned after death
            if (DataState == DataState.Lost)
                DataState = DataState.Unsold;
            //Should never happen but just in case the journal writes the same event twice
            var scanned = ScanLocations.FirstOrDefault(x => x.ScanStage == ScanStage);
            if (scanned != null)
            {
                return false;
            }
            NotificationState = ScanNotificationState.TooClose;
            ScanLocations.Add(new(ScanStage, longitude, latitude));
            return true;
        }

        private void CheckForVariant(string codexString, string localName)
        {
            var known = Variants.FirstOrDefault(x => x.VariantCodex == codexString);

            if (known != null)
            {
                known.LocalName = localName;
                known.Confirmed = true;
            }

            if (known is null)
            {
                var variantInfo = ExoData.GetVariant(codexString);

                if (variantInfo == null)
                {
                    var starType = StarType.Unknown;
                    var material = PlanetMaterial.None;
                    var colour = VariantColours.Unknown;

                    if (string.IsNullOrEmpty(codexString))
                    {
                        variantInfo = new(string.Empty, localName, colour, starType, material);
                    }
                    else
                    {
                        try
                        {
                            var typeNeeds = codexString.Split("_");//[4];

                            if (typeNeeds.Length > 4)
                            {
                                var typeneed = typeNeeds[4];
                                var variantColour = localName.Split(" - ");

                                if (variantColour.Length > 1)
                                {
                                    var colourString = variantColour[1]?.Trim();


                                    _ = Enum.TryParse(typeneed, out starType);
                                    _ = Enum.TryParse(colourString, out colour);
                                    _ = Enum.TryParse(typeneed.ToLower(), out material);

                                    variantInfo = new(codexString, localName, colour, starType, material);
                                }
                                else
                                {
                                    variantInfo = new(codexString, localName, colour, starType, material);
                                }
                            }
                            else
                            {
                                variantInfo = new(codexString, localName, colour, starType, material);
                            }
                        }
                        catch
                        {
                            variantInfo = new(codexString, localName, colour, starType, material);
                        }
                    }
                }
                known = new(new(variantInfo))
                {
                    Confirmed = true
                };
                Variants.Add(known);
            }

            if (Variants.Count > 1)
            {
                foreach (var variant in Variants)
                {
                    if (variant == known)
                        continue;
                    variant.Confirmed = false;
                }
            }
        }

        internal bool UpdateFromCodex(CodexEntryEvent.CodexEntryEventArgs codexEntry)
        {
            var scanned = ScanLocations.Where(x => x.ScanStage == OrganicScanStage.Codex);

            foreach (var loc in scanned)
            {
                if (Math.Abs(loc.Longitude - codexEntry.Longitude) < 0.001 &&
                    Math.Abs(loc.Latitude - codexEntry.Latitude) < 0.001)
                    return false;
            }
            var names = ExoData.GetNames(codexEntry.Name);

            if (names != null)
            {
                GenusCodex = names.GenusCodex;
                GenusEnglish = names.Genus;
                SpeciesEnglish = names.Species;
                SpeciesCodex = names.SpeciesCodex;
            }

            //if (WasLogged == false && ScanStage < OrganicScanStage.Codex)
            //    WasLogged = Body.WasFootfalled;

            ScanTime = codexEntry.Timestamp;
            CheckForVariant(codexEntry.Name, codexEntry.Name_Localised);

            if (ScanStage < OrganicScanStage.Codex)
                ScanStage = OrganicScanStage.Codex;

            Info = OrganicValues.GetOrganicInfo(OrganicValues.GetSpeciesCodexFromVariantCodex(codexEntry.Name), codexEntry.Name, codexEntry.Timestamp);

            if (names == null)
            {
                SpeciesLocalised = codexEntry.Name_Localised;
                Body.UpdateBioMinMaxValue();
            }


            //if (scanned != null)
            //{
            //    scanned.Longitude = codexEntry.Longitude;
            //    scanned.Latitude = codexEntry.Latitude;
            //    return;
            //}

            ScanLocations.Add(new(OrganicScanStage.Codex, codexEntry.Longitude, codexEntry.Latitude));
            return true;
        }
    }
}