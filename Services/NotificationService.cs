using EliteJournalReader;
using EliteJournalReader.Events;
using ODEliteTracker.Helpers;
using ODEliteTracker.Localisation;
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

            IPositionProvider provider = settings.Placement != NotificationPlacement.Monitor
                ? new WindowPositionProvider(window, settings.DisplayRegion, settings.XOffset, settings.YOffset)
                : settings.MonitorId.Length > 0
                    ? new MonitorPositionProvider(settings.MonitorId, settings.DisplayRegion, settings.XOffset, settings.YOffset)
                    : new PrimaryScreenPositionProvider(settings.DisplayRegion, settings.XOffset, settings.YOffset);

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

        internal void SetClipboard(string? value) => SetClipboard(value, Loc.Get("Copied To Clipboard"));

        /// <returns>True if it was copied</returns>
        internal bool SetClipboard(string? value, string message)
        {
            if (string.IsNullOrEmpty(value) || !ODMVVM.Helpers.OperatingSystem.SetStringToClipboard(value))
                return false;

            if (NotificationsEnabled && settingsStore.NotificationSettings.Options.HasFlag(NotificationOptions.CopyToClipboard))
            {
                ShowBasicNotification(new(Loc.Get("Clipboard"), [value, message], NotificationOptions.CopyToClipboard));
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
            var valueText = args.Bounty == null || args.Bounty == 0 ? Loc.Format($"{args.Fine:N0} cr fine") : Loc.Format($"{args.Bounty:N0} cr bounty");

            var notificationText = new List<string>()
            {
                args.Faction
            };

            switch (args.CrimeType)
            {
                case "assault":
                    notificationText.Add(Loc.Format($"Assaulting {victim}"));
                    break;
                case "collidedAtSpeedInNoFireZone":
                case "collidedAtSpeedInNoFireZone_hulldamage":
                    notificationText.Add(Loc.Get("Reckless Flying"));
                    break;
                case "dockingMajorBlockingLandingPad":
                case "dockingMinorBlockingLandingPad":
                    notificationText.Add(Loc.Get("Blocking Landing Pad"));
                    break;
                case "dockingMinorBlockingAirlock":
                    notificationText.Add(Loc.Get("Blocking Air Lock"));
                    break;
                case "dockingMajorTresspass":
                case "dockingMinorTresspass":
                case "onFoot_trespass":
                    notificationText.Add(Loc.Get("Trespass"));
                    break;
                case "dumpingDangerous":
                case "dumpingNearStation":
                    notificationText.Add(Loc.Get("Dumping Cargo"));
                    break;
                case "fireInNoFireZone":
                    notificationText.Add(Loc.Get("Violating No Fire Zone"));
                    break;
                case "interdiction":
                    notificationText.Add(Loc.Format($"Interdiction of {victim}"));
                    break;
                case "murder":
                case "onFoot_murder":
                    notificationText.Add(Loc.Format($"Murder of {victim}"));
                    break;
                case "onFoot_arcCutterUse":
                    notificationText.Add(Loc.Get("Arc Cutter Use"));
                    break;
                case "onFoot_carryingIllegalData":
                    notificationText.Add(Loc.Get("Carrying Illegal Data"));
                    break;
                case "onFoot_carryingIllegalGoods":
                    notificationText.Add(Loc.Get("Carrying Illegal Goods"));
                    break;
                case "onFoot_damagingDefences":
                    notificationText.Add(Loc.Get("Damaging Defences"));
                    break;
                case "onFoot_dataTransfer":
                    notificationText.Add(Loc.Get("Illegal Data Transfer"));
                    break;
                case "onFoot_detectionOfWeapon":
                    notificationText.Add(Loc.Get("Detection of Weapon"));
                    break;
                case "onFoot_eBreachUse":
                    notificationText.Add(Loc.Get("E-Breach Use"));
                    break;
                case "onFoot_failureToSubmitToPolice":
                    notificationText.Add(Loc.Get("Failure to submit to security"));
                    break;
                case "onFoot_identityTheft":
                    notificationText.Add(Loc.Get("Cloning Profile"));
                    break;
                case "onFoot_overchargedPort":
                case "onFoot_overchargeIntent":
                    notificationText.Add(Loc.Get("Overcharged Energy Link Use"));
                    break;
                case "onFoot_propertyTheft":
                    notificationText.Add(Loc.Get("Property Theft"));
                    break;
                case "onFoot_recklessEndangerment":
                    notificationText.Add(Loc.Get("Reckless Endangerment"));
                    break;
                case "passengerWanted":
                    notificationText.Add(Loc.Get("Carrying Wanted Passenger"));
                    break;
                case "piracy":
                    notificationText.Add(Loc.Format($"Piracy on {victim}"));
                    break;
                case "recklessWeaponsDischarge":
                    notificationText.Add(Loc.Get("Reckless Weapons Discharge"));
                    break;
                case "stationTamperingMinor":
                case "stationTamperingMajor":
                    notificationText.Add(Loc.Format($"Tampering with {victim}"));
                    break;
                default:
                    notificationText.Add($"{args.CrimeType} | {victim}");
                    break;

            }

            if (args.Bounty > 0 || args.Fine > 0)
            {
                notificationText.Add(valueText);
            }

            ShowBasicNotification(new NotificationArgs(Loc.Get("Crime Committed"), [.. notificationText], NotificationOptions.Crime));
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
                var countString = Loc.Count(body.BioSignalCount, $"{body.BioSignalCount} Signal", $"{body.BioSignalCount} Signals");

                Notify(() => new ExoValuableBodyNotification(settingsStore.NotificationSettings, messageOptions, body.BodyName, valueString, countString, Loc.Get("Valuable Exobiology Body")));
            }

            if (newCodexEntries.Count > 0
                && settingsStore.ExoViewSettings.NotificationOptions.HasFlag(ExoNotificationOptions.NewBioCodexEntry))
            {
                Notify(() => new NewCodexEntriesNotification(settingsStore.NotificationSettings, messageOptions, body.BodyName, newCodexEntries, Loc.Get("Possible New Genus Codex"), body.Owner.Region.Name));
            }

            if (newSpeciesEntries.Count > 0
                && settingsStore.ExoViewSettings.NotificationOptions.HasFlag(ExoNotificationOptions.NewBioSpecies))
            {
                Notify(() => new NewCodexEntriesNotification(settingsStore.NotificationSettings, messageOptions, body.BodyName, newSpeciesEntries, Loc.Get("Possible New Species Codex"), body.Owner.Region.Name));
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
                                                         Loc.Get("Valuable Body"),
                                                         [
                                                             body.PlanetClass.GetText(),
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
                                                         Loc.Get("Small Radius Body"),
                                                         [radius],
                                                         settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.HighEccentricity) && body.Eccentricity >= settings.EccentricityMin)
            {

                Notify(() => new NotableBodyNotification(BodyNotification.HighEccentricity, body,
                                                         Loc.Get("High Eccentricity Body"),
                                                         [Loc.Format($"Eccentricity: {body.Eccentricity:N4}")],
                                                         settingsStore.NotificationSettings, messageOptions));
            }

            if (body.Parents != null && settings.BodyNotifications.HasFlag(BodyNotification.NestedMoon)
                && body.Parents.Count > 1
               && body.Parents[0].Type == ParentType.Planet
               && body.Parents[1].Type == ParentType.Planet)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.NestedMoon, body,
                                                         Loc.Get("Nested Moon"),
                                                         [],
                                                         settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.FastRotation)
               && body.TidalLock == false
               && Math.Abs(body.RotationPeriod * 24) <= settings.FastRotationMin)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.FastRotation, body,
                                                         Loc.Get("Fast Rotating Body"),
                                                         [Loc.Format($"Period: {Math.Abs(body.RotationPeriod * 24):N1} hours")],
                                                         settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.FastOrbit)
                && Math.Abs(body.OrbitalPeriod * 24) <= settings.FastOrbit)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.FastOrbit, body,
                                                         Loc.Get("Body With Fast Orbit"),
                                                         [Loc.Format($"Period: {Math.Abs(body.OrbitalPeriod * 24):N1} hours")],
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
                                                                          Loc.Get("Body With Wide Ring"),
                                                                          [Loc.Format($"{ringName}\nWidth: {widthLs} | {widthUser}\nParent Radius: {radius}")],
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

                    var message = Loc.Format($"Moon Orbit: {Format(body.SemiMajorAxis)}");

                    // Only worth showing periapsis separately if the orbit is noticeably eccentric
                    if (body.Eccentricity >= 0.01)
                        message += Loc.Format($"\nPeriapsis: {Format(periapsis)}");

                    message += Loc.Format($"\nRing Radius: {Format(rings.OuterRad)}");

                    Notify(() => new NotableBodyNotification(BodyNotification.ShepherdMoon, body,
                                                                          Loc.Get("Shepherd Moon"),
                                                                          [message],
                                                                          settingsStore.NotificationSettings, messageOptions));
                }
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.GreenGasGiant) && codexGreen)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.GreenGasGiant, body,
                                                         Loc.Get("Green Gas Giant"),
                                                         [
                                                             body.PlanetClass.GetText(),
                                                             Loc.Format($"Surface Temp: {body.SurfaceTemp:N2} K"),
                                                             Loc.Get("Confirmed by codex entry")
                                                         ],
                                                         settingsStore.NotificationSettings, messageOptions));
            }
            else if (settings.BodyNotifications.HasFlag(BodyNotification.GreenGasGiant)
                && GreenGasGiantHelper.Predict(body.PlanetClass, body.SurfaceTemp, body.MassEM, body.Radius) is { } ggg)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.GreenGasGiant, body,
                                                         Loc.Get("Potential Green Gas Giant"),
                                                         [
                                                             body.PlanetClass.GetText(),
                                                             Loc.Format($"Surface Temp: {body.SurfaceTemp:N2} K"),
                                                             Loc.Format($"Cloud layer {ggg.Layer} on {ggg.Crack:N0} K boundary")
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

                sb.AppendLine(body.GeoSignalCount > 0 ? Loc.Count(body.GeoSignalCount, $"{body.GeoSignalCount} Geo Signal", $"{body.GeoSignalCount} Geo Signals") : Loc.Get("No Geological"));
                sb.AppendLine(body.BioSignalCount > 0 ? Loc.Count(body.BioSignalCount, $"{body.BioSignalCount} Bio Signal", $"{body.BioSignalCount} Bio Signals") : Loc.Get("No Biological"));

                Notify(() => new NotableBodyNotification(BodyNotification.SmallPlanet, body,
                                                                  Loc.Get("Large Radius Rocky Body"),
                                                                  [sb.ToString().TrimEnd('\r', '\n')],
                                                                  settingsStore.NotificationSettings, messageOptions));

            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.LandableTerraformable) && body.Terraformable)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.LandableTerraformable, body,
                                                                  Loc.Get("Landable Terraformable Body"),
                                                                  [body.TerraformState.GetText()],
                                                                  settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.LandableWithRings) && body.Rings?.Count > 0)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.LandableWithRings, body,
                                                                  Loc.Get("Landable Body With Rings"),
                                                                  [string.Empty],
                                                                  settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.LandableHighGravity) && body.SurfaceGravity >= settings.HighSurfaceGravity)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.LandableHighGravity, body,
                                                                  Loc.Get("Landable High Gravity Body"),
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
                                                                  Loc.Get("Landable Large Radius Body"),
                                                                  [radius],
                                                                  settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.BioSignals) && body.BioSignalCount > 0)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.BioSignals, body,
                                                         Loc.Get("Body With Biological Signals"),
                                                         [Loc.Count(body.BioSignalCount, $"{body.BioSignalCount} Biological Signal", $"{body.BioSignalCount} Biological Signals")],
                                                         settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.MiningSignals) && body.PlanetaryMiningSignalCount > 0)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.MiningSignals, body,
                                                         Loc.Get("Body With Mining Locations"),
                                                         [Loc.Count(body.PlanetaryMiningSignalCount, $"{body.PlanetaryMiningSignalCount} Mining Location", $"{body.PlanetaryMiningSignalCount} Mining Locations")],
                                                         settingsStore.NotificationSettings, messageOptions));
            }

            if (settings.BodyNotifications.HasFlag(BodyNotification.GeoSignals) && body.GeoSignalCount > 0)
            {
                Notify(() => new NotableBodyNotification(BodyNotification.GeoSignals, body,
                                                         Loc.Get("Body With Geological Signals"),
                                                         [Loc.Count(body.GeoSignalCount, $"{body.GeoSignalCount} Geological Signal", $"{body.GeoSignalCount} Geological Signals")],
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
                    history.Add(Loc.Get("Ship Scan"), ship.Message,
                        [ship.ShipType, ship.TargetType, ship.Faction,
                         ship.BountyVis == Visibility.Visible ? ship.BountyString : null,
                         ship.PowerVis == Visibility.Visible ? ship.PowerString : null]);
                    break;
                case DockingNotification docking:
                    history.Add(Loc.Get("Docking"), docking.Message, [docking.Reason]);
                    break;
                case NotableBodyNotification body:
                    history.Add(Loc.Get("Exploration"), body.Header, body.Messages);
                    break;
                case ExoBioNotification bio:
                    history.Add(Loc.Get("Exobiology"), bio.Header.Replace("\n", " - "), [bio.ScanStage, bio.EstimatedValue, bio.ColonyRange]);
                    break;
                case ExoValuableBodyNotification valuable:
                    history.Add(Loc.Get("Exobiology"), valuable.Message, [valuable.BodyName, valuable.Value, valuable.BioCount]);
                    break;
                case NewCodexEntriesNotification codex:
                    history.Add(Loc.Get("Exobiology"), codex.Message, [codex.BodyName, codex.Region, .. codex.NewEntries.Select(x => x.Name)]);
                    break;
            }
        }

        private static string GetCategory(NotificationOptions type) => type switch
        {
            NotificationOptions.CopyToClipboard => Loc.Get("Clipboard"),
            NotificationOptions.FleetCarrierReady or NotificationOptions.SqaudCarrierReady => Loc.Get("Carrier"),
            NotificationOptions.SpanshRefuel => "Spansh",
            NotificationOptions.WebServer => Loc.Get("Web Server"),
            NotificationOptions.FarRig => Loc.Get("Mining"),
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