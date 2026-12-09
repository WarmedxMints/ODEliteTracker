using EliteJournalReader;
using EliteJournalReader.Events;
using Newtonsoft.Json.Linq;
using ODEliteTracker.Services;
using ODJournalDatabase.JournalManagement;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ODEliteTracker.Stores
{
    public sealed class ScreenshotLogProcessor : LogProcessorBase
    {
        private readonly IManageJournalEvents journalManager;
        private readonly ScreenshotConverterService _converter;
        private readonly SettingsStore _settingsStore;

        public override string StoreName => "Screenshot Converter";

        public override Dictionary<JournalTypeEnum, bool> EventsToParse { get; } = new()
        {
            { JournalTypeEnum.Screenshot, false }
        };

        public ScreenshotLogProcessor(IManageJournalEvents journalManager, ScreenshotConverterService converter, SettingsStore settingsStore)
        {
            this.journalManager = journalManager;
            _converter = converter;
            _settingsStore = settingsStore;
            this.journalManager.RegisterLogProcessor(this);
        }

        public override DateTime GetJournalAge(DateTime defaultAge) => DateTime.UtcNow;

        public override Task ParseHistoryStream(JournalEntry entry) => Task.CompletedTask;

        public override void ParseJournalEvent(JournalEntry evt)
        {
            if (!IsLive || !EventsToParse.ContainsKey(evt.EventType))
                return;

            if (evt.EventData is not ScreenshotEvent.ScreenshotEventArgs screenshot)
                return;    

            if (string.IsNullOrWhiteSpace(screenshot.Filename))
                return;

            var settings = _settingsStore.ScreenshotSettings;
            var utcTimestamp = screenshot.Timestamp.ToUniversalTime();
            _ = _converter.ConvertScreenshotAsync(settings, screenshot.Filename, utcTimestamp, screenshot.System, screenshot.Body);
        }

        public override void ClearData() { }
        public override void SaveData() { }
        public override void Dispose()
        {
            journalManager.UnregisterLogProcessor(this);
        }
    }
}
