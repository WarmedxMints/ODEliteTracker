using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Helpers;
using ODEliteTracker.Models;
using ODEliteTracker.Models.Exploration;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.Models.Settings;
using ODEliteTracker.Notifications;
using ODEliteTracker.Notifications.Docking;
using ODEliteTracker.Notifications.ExplorationNotifications;
using ODEliteTracker.Notifications.ScanNotification;
using ODEliteTracker.Notifications.Test;
using ODEliteTracker.Stores;
using ODMVVM.Helpers;
using System.Text;
using System.Windows;
using ToastNotifications;
using ToastNotifications.Core;
using ToastNotifications.Lifetime;
using ToastNotifications.Position;

namespace ODEliteTracker.Services
{
    public sealed class NotificationService(SettingsStore settingsStore, NotificationHistoryService history)
    {
        private readonly SettingsStore settingsStore = settingsStore;
        private readonly NotificationHistoryService history = history;
        private Notifier? notifier;
        private MessageOptions? messageOptions;

        // Ships already shown and when each was last scanned. The game logs a new scan for every change of target or subsystem
        private readonly Dictionary<string, DateTime> shipsShown = [];
        // Scenarios can be run again without leaving, often with the same names, so a ship not scanned for this long is shown again.
        // Kept long as some fights take several minutes, and a kill you are paid for clears the ship straight away
        private static readonly TimeSpan shipForgottenAfter = TimeSpan.FromMinutes(10);
        private DockingNotification? dockingNotification;

        private bool NotificationsEnabled => settingsStore.NotificationSettings.NotificationsEnabled;

        internal void Initialise(Window window)
        {
            UpdateNotificationSettings(settingsStore.NotificationSettings, window);
        }

        public void UpdateNotificationSettings(NotificationSettings settings, Window window)
        {
            notifier?.Dispose();
            // Any still waiting are dropped without being closed
            shipsShown.Clear();
            dockingNotification = null;

            IPositionProvider provider = settings.Placement == NotificationPlacement.Monitor ?
                new PrimaryScreenPositionProvider(settings.DisplayRegion, settings.XOffset, settings.YOffset) :
                new WindowPositionProvider(window, settings.DisplayRegion, settings.XOffset, settings.YOffset);

            notifier = new Notifier(cfg =>
            {
                cfg.LifetimeSupervisor = new TimeAndCountBasedLifetimeSupervisor(TimeSpan.FromSeconds(settings.DisplayTime), MaximumNotificationCount.FromCount(settings.MaxNotificationCount));
                cfg.PositionProvider = provider;
                cfg.DisplayOptions.Width = GetNotificationWidth(settings.Size);
                cfg.DisplayOptions.TopMost = true;
                cfg.Dispatcher = Application.Current.Dispatcher;
            });

            messageOptions = new MessageOptions()
            {
                FontSize = GetFontSize(settings.Size),
                FreezeOnMouseEnter = true,
                UnfreezeOnMouseLeave = true,
                ShowCloseButton = false,
                CloseClickAction = OnNotificationClose,
                NotificationClickAction = OnNotificationClick,
                Tag = string.Empty,
            };
        }

        /// <summary>Call after the app font changes, each font has its own sizes.</summary>
        internal void UpdateFontSize()
        {
            if (messageOptions != null)
                messageOptions.FontSize = GetFontSize(settingsStore.NotificationSettings.Size);
        }

        private void OnNotificationClick(NotificationBase notificationBase)
        {
            if (notificationBase is TestNotification)
            {
                ODMVVM.Helpers.OperatingSystem.OpenUrl("https://github.com/WarmedxMints/ODEliteTracker");
            }
            notificationBase.Close();
        }

        private void OnNotificationClose(NotificationBase notificationBase)
        {
            if (notificationBase is DockingNotification)
            {
                dockingNotification = null;
            }
        }

        internal void ShowTestNotification(NotificationSettings notificationSettings)
        {
            if (notifier == null || messageOptions == null)
                return;
            Notify(() => new TestNotification(string.Empty, messageOptions, notificationSettings));
        }

        internal void SetClipboard(string? value) => SetClipboard(value, "Copied To Clipboard");

        /// <returns>True if it was copied</returns>
        internal bool SetClipboard(string? value, string message)
        {
            if (string.IsNullOrEmpty(value) || !ODMVVM.Helpers.OperatingSystem.SetStringToClipboard(value))
                return false;

            if (NotificationsEnabled && settingsStore.NotificationSettings.Options.HasFlag(NotificationOptions.CopyToClipboard))
            {
                ShowBasicNotification(new("Clipboard", [value, message], NotificationOptions.CopyToClipboard));
            }
            return true;
        }

        internal void ShowBasicNotification(NotificationArgs args)
        {
            if (notifier == null || messageOptions == null)
                return;
            if (NotificationsEnabled == false || settingsStore.NotificationSettings.Options.HasFlag(args.Type) == false)
                return;

            Notify(() => new BasicNotification(string.Empty, messageOptions, args, settingsStore.NotificationSettings));
        }

        /// <summary>Call after leaving the area, so ships are shown again if they are met somewhere else.</summary>
        internal void ForgetShownShips()
        {
            Application.Current.Dispatcher.InvokeAsync(shipsShown.Clear);
        }

        /// <summary>Call when a ship is destroyed, so another with the same name is shown.</summary>
        internal void ForgetShownShip(string name)
        {
            Application.Current.Dispatcher.InvokeAsync(() => shipsShown.Remove(name));
        }

        internal void ShowShipTargetedNotification(DateTime scanned, string name, string type, TargetType targetType, int bounty, string faction, string? power)
        {
            if (notifier == null || messageOptions == null)
                return;
            if (NotificationsEnabled == false || settingsStore.NotificationSettings.Options.HasFlag(NotificationOptions.ShipScanned) == false)
                return;

            Application.Current.Dispatcher.InvokeAsync(() =>
            {
                var shownBefore = shipsShown.TryGetValue(name, out var lastScan) && scanned - lastScan < shipForgottenAfter;
                shipsShown[name] = scanned;
                if (shownBefore)
                    return;

                Notify(() => new ShipScannedNotification(name, messageOptions, settingsStore.NotificationSettings, type, targetType, bounty, faction, power));
            });
        }

        internal void ShowDockingNotification(string header, DockingDeniedReason reason)
        {
            if (notifier == null || messageOptions == null)
                return;
            if (NotificationsEnabled == false || settingsStore.NotificationSettings.Options.HasFlag(NotificationOptions.Docking) == false)
                return;

            Application.Current.Dispatcher.InvokeAsync(() =>
            {
                if (dockingNotification != null)
                {
                    var oldReason = dockingNotification.Reason;
                    dockingNotification.Update(reason);
                    if (dockingNotification.Reason != oldReason)
                        AddToHistory(dockingNotification);
                    return;
                }

                dockingNotification = new DockingNotification(header, messageOptions, settingsStore.NotificationSettings, reason);
                Notify(() => dockingNotification);
            });
        }

        internal void ShowCrimeNotification(CommitCrimeEvent.CommitCrimeEventArgs args)
        {
            if (notifier == null || messageOptions == null)
                return;
            if (NotificationsEnabled == false || settingsStore.NotificationSettings.Options.HasFlag(NotificationOptions.Crime) == false)
                return;

            var victim = string.IsNullOrEmpty(args.Victim_Localised) ? args.Victim : args.Victim_Localised;
            var valueText = args.Bounty == null || args.Bounty == 0 ? $"{args.Fine:N0} cr fine" : $"{args.Bounty:N0} cr bounty";

            var notificationText = new List<string>()
            {
                args.Faction
            };

            switch (args.CrimeType)
            {
                case "assault":
                    notificationText.Add($"Assaulting {victim}");
                    break;
                case "collidedAtSpeedInNoFireZone":
                case "collidedAtSpeedInNoFireZone_hulldamage":
                    notificationText.Add("Reckless Flying");
                    break;
                case "dockingMajorBlockingLandingPad":
                case "dockingMinorBlockingLandingPad":
                    notificationText.Add("Blocking Landing Pad");
                    break;
                case "dockingMinorBlockingAirlock":
                    notificationText.Add("Blocking Air Lock");
                    break;
                case "dockingMajorTresspass":
                case "dockingMinorTresspass":
                case "onFoot_trespass":
                    notificationText.Add("Trespass");
                    break;
                case "dumpingDangerous":
                case "dumpingNearStation":
                    notificationText.Add("Dumping Cargo");
                    break;
                case "fireInNoFireZone":
                    notificationText.Add("Violating No Fire Zone");
                    break;
                case "interdiction":
                    notificationText.Add($"Interdiction of {victim}");
                    break;
                case "murder":
                case "onFoot_murder":
                    notificationText.Add($"Murder of {victim}");
                    break;
                case "onFoot_arcCutterUse":
                    notificationText.Add("Arc Cutter Use");
                    break;
                case "onFoot_carryingIllegalData":
                    notificationText.Add("Carring Illegal Data");
                    break;
                case "onFoot_carryingIllegalGoods":
                    notificationText.Add("Carring Illegal Goods");
                    break;
                case "onFoot_damagingDefences":
                    notificationText.Add("Damging Defences");
                    break;
                case "onFoot_dataTransfer":
                    notificationText.Add("Illegal Data Transfer");
                    break;
                case "onFoot_detectionOfWeapon":
                    notificationText.Add("Detection of Weapon");
                    break;
                case "onFoot_eBreachUse":
                    notificationText.Add("E-Breach Use");
                    break;
                case "onFoot_failureToSubmitToPolice":
                    notificationText.Add("Failure to submit to security");
                    break;
                case "onFoot_identityTheft":
                    notificationText.Add("Cloning Profile");
                    break;
                case "onFoot_overchargedPort":
                case "onFoot_overchargeIntent":
                    notificationText.Add("Overcharged Energy Link Use");
                    break;
                case "onFoot_propertyTheft":
                    notificationText.Add("Property Theft");
                    break;
                case "onFoot_recklessEndangerment":
                    notificationText.Add("Reckless Endangerment");
                    break;
                case "passengerWanted":
                    notificationText.Add("Carrying Wanted Passenger");
                    break;
                case "piracy":
                    notificationText.Add($"Piracy on {victim}");
                    break;
                case "recklessWeaponsDischarge":
                    notificationText.Add("Reckless Weapons Discharge");
                    break;
                case "stationTamperingMinor":
                case "stationTamperingMajor":
                    notificationText.Add($"Tampering with {victim}");
                    break;
                default:
                    notificationText.Add($"{args.CrimeType} | {victim}");
                    break;

            }

            if (args.Bounty > 0 || args.Fine > 0)
            {
                notificationText.Add(valueText);
            }

            ShowBasicNotification(new NotificationArgs("Commit Crime", [.. notificationText], NotificationOptions.Crime));
        }

        internal void NewExoNotifications(SystemBody body, Dictionary<string, bool> newCodexEntries, Dictionary<string, bool> newSpeciesEntries)
        {
            if (notifier == null || messageOptions == null)
                return;
            if (!settingsStore.NotificationSettings.NotificationsEnabled)
                return;

            if (settingsStore.ExoViewSettings.NotificationOptions.HasFlag(ExoNotificationOptions.ValuableBioPlanet)
               && body.MinExoValue >= settingsStore.ExoViewSettings.ExoValuableBodyValue)
            {
                var min = body.MinExoValue;
                var max = body.MaxExoValue;
                var valueString = string.Empty;

                valueString = min == max ? $"{EliteHelpers.FormatNumber(max)}" : $"{EliteHelpers.FormatNumber(min)} - {EliteHelpers.FormatNumber(max)}";
                var countString = body.BioSignalCount > 1 ? $"{body.BioSignalCount} Signals" : $"{body.BioSignalCount} Signal";

                Notify(() => new ExoValuableBodyNotification(settingsStore.NotificationSettings, messageOptions, body.BodyName, valueString, countString, "Valuable Exobiology Body"));
            }

            if (newCodexEntries.Count > 0
                && settingsStore.ExoViewSettings.NotificationOptions.HasFlag(ExoNotificationOptions.NewBioCodexEntry))
            {
                Notify(() => new NewCodexEntriesNotification(settingsStore.NotificationSettings, messageOptions, body.BodyName, newCodexEntries, "Possible New Genus Codex", body.Owner.Region.Name));
            }

            if (newSpeciesEntries.Count > 0
                && settingsStore.ExoViewSettings.NotificationOptions.HasFlag(ExoNotificationOptions.NewBioSpecies))
            {
                Notify(() => new NewCodexEntriesNotification(settingsStore.NotificationSettings, messageOptions, body.BodyName, newSpeciesEntries, "Possible New Species Codex", body.Owner.Region.Name));
            }
        }

        internal void ShowExoBioNotification(OrganicScanItem knownBio, string header = "")
        {
            if (notifier == null || messageOptions == null)
                return;
            if (!settingsStore.NotificationSettings.NotificationsEnabled
                || !settingsStore.ExoViewSettings.NotificationOptions.HasFlag(ExoNotificationOptions.BioScanned))
                return;

            Notify(() => new ExoBioNotification(knownBio, header, settingsStore.NotificationSettings, messageOptions, settingsStore));
        }

        internal void CheckForNotableNotifications(SystemBody body, bool codexGreen = false)
        {
            if (notifier == null || messageOptions == null)
                return;
            if (settingsStore.NotificationSettings.NotificationsEnabled == false)
                return;

            var settings = settingsStore.ExplorationViewSettings.BodyNotificationOptions;

            if (settings.BodyNotifications.HasFlag(BodyNotification.WorthMapping) && body.MappedValue >= settingsStore.ExplorationViewSettings.WorthMappingValue)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.WorthMapping, body,
                                                         "Valuable Body",
                                                         [
                                                             body.PlanetClass.GetEnumDescription(),
                                                             $"{body.MappedValue:N0} cr",
                                                             $"{body.DistanceFromArrivalLs:N0} ls",
                                                         ], settingsStore.NotificationSettings, messageOptions));

            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.SmallPlanet) && body.Radius <= settings.SmallRadius)
            {
                var radius = settingsStore.ExplorationViewSettings.DistanceUnit switch
                {
                    Distance.Miles => $"{body.Radius * 0.62137:N0} mi",
                    _ => $"{body.Radius:N0} km"
                };

                Notify(() => new NotableBodyNotification(BodyNotification.SmallPlanet, body,
                                                         "Small Radius Body",
                                                         [radius],
                                                         settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.HighEccentricity) && body.Eccentricity >= settings.EccentricityMin)
            {

                Notify(() => new NotableBodyNotification(BodyNotification.HighEccentricity, body,
                                                         "High Eccentricity Body",
                                                         [$"Eccentricity: {body.Eccentricity:N4}"],
                                                         settingsStore.NotificationSettings, messageOptions));
            }

            if (body.Parents != null && settings.BodyNotifications.HasFlag(BodyNotification.NestedMoon)
                && body.Parents.Count > 1
               && body.Parents[0].Type == ParentType.Planet
               && body.Parents[1].Type == ParentType.Planet)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.NestedMoon, body,
                                                         "Nested Moon",
                                                         [],
                                                         settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.FastRotation)
               && body.TidalLock == false
               && Math.Abs(body.RotationPeriod * 24) <= settings.FastRotationMin)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.FastRotation, body,
                                                         "Fast Rotating Body",
                                                         [$"Period: {Math.Abs(body.RotationPeriod * 24):N1} hours"],
                                                         settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.FastOrbit)
                && Math.Abs(body.OrbitalPeriod * 24) <= settings.FastOrbit)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.FastOrbit, body,
                                                         "Body With Fast Orbit",
                                                         [$"Period: {Math.Abs(body.OrbitalPeriod * 24):N1} hours"],
                                                         settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.WideRings)
               && body.Rings?.Count > 0)
            {
                if (body.Rings == null)
                    return;
                var rings = body.Rings.Where(x => !x.Name.Contains("Belt"));

                foreach (var ring in rings)
                {
                    var ringWidth = ring.OuterRad - ring.InnerRad;

                    if (ringWidth > body.Radius * 1000 * settings.RingWidthRadiusMultiplier)
                    {
                        var ringName = ring.Name.Replace(body.BodyName, "").Trim();

                        var widthLs = $"{ringWidth * 3.3356e-9:N2} ls";
                        var widthUser = settingsStore.ExplorationViewSettings.DistanceUnit switch
                        {
                            Distance.Miles => $"{ringWidth * 0.00062137:N0} mi",
                            _ => $"{ringWidth / 1000:N0} km"
                        };

                        var radius = settingsStore.ExplorationViewSettings.DistanceUnit switch
                        {
                            Distance.Miles => $"{body.Radius * 0.62137:N0} mi",
                            _ => $"{body.Radius:N0} km"
                        };

                        Notify(() => new NotableBodyNotification(BodyNotification.WideRings, body,
                                                                          "Body With Wide Ring",
                                                                          [$"{ringName}\nWidth: {widthLs} | {widthUser}\nParent Radius: {radius}"],
                                                                          settingsStore.NotificationSettings, messageOptions));
                    }
                }
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.ShepherdMoon)
                && body.Parents is { Count: > 0 }
                && body.Parents.First().Type != ParentType.Null)
            {
                var parent = GetParent(body);

                var parentRings = parent?.Rings?.Where(x => !x.Name.Contains("Belt")).LastOrDefault();

                // Closest approach to the parent: periapsis = a * (1 - e)
                var periapsis = body.SemiMajorAxis * (1 - body.Eccentricity);

                if (parentRings is { } rings && rings.OuterRad > periapsis)
                {
                    var unit = settingsStore.ExplorationViewSettings.DistanceUnit;
                    string Format(double metres)
                    {
                        var user = unit switch
                        {
                            Distance.Miles => $"{metres / 1609.344:N0} mi",
                            _ => $"{metres / 1000:N0} km"
                        };
                        return $"{metres / 299_792_458:N2} ls | {user}";
                    }

                    var message = $"Moon Orbit: {Format(body.SemiMajorAxis)}";

                    // Only worth showing periapsis separately if the orbit is noticeably eccentric
                    if (body.Eccentricity >= 0.01)
                        message += $"\nPeriapsis: {Format(periapsis)}";

                    message += $"\nRing Radius: {Format(rings.OuterRad)}";

                    Notify(() => new NotableBodyNotification(BodyNotification.ShepherdMoon, body,
                                                                          "Shepherd Moon",
                                                                          [message],
                                                                          settingsStore.NotificationSettings, messageOptions));
                }
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.GreenGasGiant) && codexGreen)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.GreenGasGiant, body,
                                                         "Green Gas Giant",
                                                         [
                                                             body.PlanetClass.GetEnumDescription(),
                                                             $"Surface Temp: {body.SurfaceTemp:N2} K",
                                                             "Confirmed by codex entry"
                                                         ],
                                                         settingsStore.NotificationSettings, messageOptions));
            }
            else if (settings.BodyNotifications.HasFlag(BodyNotification.GreenGasGiant)
                && GreenGasGiantHelper.Predict(body.PlanetClass, body.SurfaceTemp, body.MassEM, body.Radius) is { } ggg)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.GreenGasGiant, body,
                                                         "Potential Green Gas Giant",
                                                         [
                                                             body.PlanetClass.GetEnumDescription(),
                                                             $"Surface Temp: {body.SurfaceTemp:N2} K",
                                                             $"Cloud layer {ggg.Layer} on {ggg.Crack:N0} K boundary"
                                                         ],
                                                         settingsStore.NotificationSettings, messageOptions));
            }

            if (body.Landable == false)
            {
                return;
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.LargeRocky)
                && body.PlanetClass == PlanetClass.RockyBody
                && body.Radius >= settings.LargeRadiusRocky)
            {
                var sb = new StringBuilder();

                sb.AppendLine(settingsStore.ExplorationViewSettings.DistanceUnit switch
                {
                    Distance.Miles => $"{body.Radius * 0.62137:N0} mi",
                    _ => $"{body.Radius:N0} km"
                });

                sb.AppendLine(body.GeoSignalCount > 0 ? $"{body.GeoSignalCount} Geo Signals" : "No Geological");
                sb.AppendLine(body.GeoSignalCount > 0 ? $"{body.GeoSignalCount} Bio Signals" : "No Biological");

                Notify(() => new NotableBodyNotification(BodyNotification.SmallPlanet, body,
                                                                  "Large Radius Rocky Body",
                                                                  [sb.ToString().TrimEnd('\r', '\n')],
                                                                  settingsStore.NotificationSettings, messageOptions));

            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.LandableTerraformable) && body.Terraformable)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.LandableTerraformable, body,
                                                                  "Landable Terraformable Body",
                                                                  [body.TerraformState.GetEnumDescription()],
                                                                  settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.LandableWithRings) && body.Rings?.Count > 0)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.LandableWithRings, body,
                                                                  "Landable Body With Rings",
                                                                  [string.Empty],
                                                                  settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.LandableHighGravity) && body.SurfaceGravity >= settings.HighSurfaceGravity)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.LandableHighGravity, body,
                                                                  "Landable High Gravity Body",
                                                                  [$"{body.SurfaceGravity:N2} g"],
                                                                  settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.LandableLargeRadius) && body.Radius >= settings.LargeRadius)
            {
                var radius = settingsStore.ExplorationViewSettings.DistanceUnit switch
                {
                    Distance.Miles => $"{body.Radius * 0.62137:N0} mi",
                    _ => $"{body.Radius:N0} km"
                };

                Notify(() => new NotableBodyNotification(BodyNotification.LandableLargeRadius, body,
                                                                  "Landable Large Radius Body",
                                                                  [radius],
                                                                  settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.BioSignals) && body.BioSignalCount > 0)
            {
                var message = body.BioSignalCount > 1 ? "Signals" : "Signal";

                Notify(() => new NotableBodyNotification(BodyNotification.BioSignals, body,
                                                         "Body with Biological Signals",
                                                         [$"{body.BioSignalCount} Biological {message}"],
                                                         settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.MiningSignals) && body.PlanetaryMiningSignalCount > 0)
            {
                var message = body.PlanetaryMiningSignalCount > 1 ? "Locationss" : "Locations";

                Notify(() => new NotableBodyNotification(BodyNotification.MiningSignals, body,
                                                         "Body with Mining Locations",
                                                         [$"{body.PlanetaryMiningSignalCount} Mining {message}"],
                                                         settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.GeoSignals) && body.GeoSignalCount > 0)
            {
                var message = body.GeoSignalCount > 1 ? "Signals" : "Signal";

                Notify(() => new NotableBodyNotification(BodyNotification.GeoSignals, body,
                                                         "Body with Geological Signals",
                                                         [$"{body.GeoSignalCount} Geological {message}"],
                                                         settingsStore.NotificationSettings, messageOptions));
            }
        }

        private static SystemBody? GetParent(SystemBody body)
        {
            var parentId = body.Parents?.First().BodyID;

            if (parentId == null)
            {
                return null;
            }

            var parent = body.Owner.Bodies.Values.FirstOrDefault(b => b.BodyId == parentId);

            if (parent == null || parent is not SystemBody ret)
            {
                return null;
            }
            return ret;
        }

        private void Notify<T>(Func<T> createNotificationFunc) where T : INotification
        {
            if (notifier == null || messageOptions == null)
                return;
            Application.Current.Dispatcher.InvokeAsync(() =>
            {
                var notification = createNotificationFunc();
                notifier.Notify(() => notification);
                AddToHistory(notification);
            });
        }

        private void AddToHistory(INotification notification)
        {
            switch (notification)
            {
                case BasicNotification basic:
                    history.Add(GetCategory(basic.Args.Type), basic.Args.Header, basic.Args.Text);
                    break;
                case ShipScannedNotification ship:
                    history.Add("Ship Scan", ship.Message,
                        [ship.ShipType, ship.TargetType, ship.Faction,
                         ship.BountyVis == Visibility.Visible ? ship.BountyString : null,
                         ship.PowerVis == Visibility.Visible ? ship.PowerString : null]);
                    break;
                case DockingNotification docking:
                    history.Add("Docking", docking.Message, [docking.Reason]);
                    break;
                case NotableBodyNotification body:
                    history.Add("Exploration", body.Header, body.Messages);
                    break;
                case ExoBioNotification bio:
                    history.Add("Exobiology", bio.Header.Replace("\n", " - "), [bio.ScanStage, bio.EstimatedValue, bio.ColonyRange]);
                    break;
                case ExoValuableBodyNotification valuable:
                    history.Add("Exobiology", valuable.Message, [valuable.BodyName, valuable.Value, valuable.BioCount]);
                    break;
                case NewCodexEntriesNotification codex:
                    history.Add("Exobiology", codex.Message, [codex.BodyName, codex.Region, .. codex.NewEntries.Select(x => x.Name)]);
                    break;
            }
        }

        private static string GetCategory(NotificationOptions type) => type switch
        {
            NotificationOptions.CopyToClipboard => "Clipboard",
            NotificationOptions.FleetCarrierReady or NotificationOptions.SqaudCarrierReady => "Carrier",
            NotificationOptions.SpanshRefuel => "Spansh",
            NotificationOptions.WebServer => "Web Server",
            _ => type.ToString()
        };

        private static double GetNotificationWidth(NotificationSize size)
        {
            return size switch
            {
                NotificationSize.Medium => 500,
                NotificationSize.Large => 750,
                _ => 350
            };
        }

        private static double GetFontSize(NotificationSize size)
        {
            return size switch
            {
                NotificationSize.Medium => (double)Application.Current.Resources["AppFontLarge"],
                NotificationSize.Large => (double)Application.Current.Resources["AppFontExLarge"],
                _ => (double)Application.Current.Resources["AppFontRegular"]
            };
        }

        internal void Dispose()
        {
            notifier?.Dispose();
        }
    }
}