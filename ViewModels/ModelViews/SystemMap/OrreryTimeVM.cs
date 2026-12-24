using ODEliteTracker.Localisation;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.SystemMap
{
    /// <summary>The time the orrery is showing and how fast it goes by, with controls like a video's.</summary>
    public sealed class OrreryTimeVM : ODObservableObject
    {
        private readonly (string Name, double Seconds)[] speeds =
        [
            (Loc.Get("Real time"), 1),
            (Loc.Get("1 minute a second"), 60),
            (Loc.Get("10 minutes a second"), 600),
            (Loc.Get("1 hour a second"), 3600),
            (Loc.Get("6 hours a second"), 21_600),
            (Loc.Get("1 day a second"), 86_400),
            (Loc.Get("1 week a second"), 604_800),
            (Loc.Get("1 month a second"), 2_629_800),
            (Loc.Get("6 months a second"), 15_778_800),
            (Loc.Get("1 year a second"), 31_557_600),
            (Loc.Get("10 years a second"), 315_576_000),
            (Loc.Get("100 years a second"), 3_155_760_000),
        ];

        /// <summary>How far the game is ahead.</summary>
        public const int YearsAhead = 1286;
        /// <summary>Anything changing more often than this each second can't be read.</summary>
        private const double ReadableChanges = 8;

        public OrreryTimeVM()
        {
            SlowerCommand = new ODRelayCommand(_ => Step--, _ => Step > -speeds.Length);
            FasterCommand = new ODRelayCommand(_ => Step++, _ => Step < speeds.Length);
            BackwardsCommand = new ODRelayCommand(_ => Step = -1);
            ForwardsCommand = new ODRelayCommand(_ => Step = 1);
            StopCommand = new ODRelayCommand(_ => Step = 0);
            NowCommand = new ODRelayCommand(_ => GoToNow());
            DatePicker = new(() => Time, GoTo);
        }

        public ICommand SlowerCommand { get; }
        public ICommand FasterCommand { get; }
        public ICommand BackwardsCommand { get; }
        public ICommand ForwardsCommand { get; }
        public ICommand StopCommand { get; }
        public ICommand NowCommand { get; }
        public GameDatePickerVM DatePicker { get; }

        #region Time
        private DateTime time = DateTime.UtcNow;
        /// <summary>UTC, as the game uses. The orrery moves this on.</summary>
        public DateTime Time
        {
            get => time;
            set
            {
                if (SetProperty(ref time, value))
                    OnPropertyChanged(nameof(TimeText));
            }
        }

        /// <summary>Leaves dashes in place of what is going by too fast to read.</summary>
        public string TimeText
        {
            get
            {
                var day = IsReadable(86_400) ? $"{Time:dd}" : "––";
                var month = IsReadable(2_629_800) ? $"{Time:MMM}" : "—";
                var hour = IsReadable(3600) ? $"{Time:HH}" : "––";
                var minute = IsReadable(60) ? $"{Time:mm}" : "––";
                var second = IsReadable(1) ? $"{Time:ss}" : "––";
                return $"{hour}:{minute}:{second}  {day} {month} {Time.Year + YearsAhead}";
            }
        }

        private bool IsReadable(double seconds) => Math.Abs(Speed) <= seconds * ReadableChanges;

        /// <summary>True until the user stops it, changes the speed or goes to another date.</summary>
        public bool IsLive { get; private set; } = true;

        public void GoToNow()
        {
            Step = 1;
            Time = DateTime.UtcNow;
            IsLive = true;
        }

        /// <summary>Stops there, so there is time to look at it.</summary>
        private void GoTo(DateTime date)
        {
            Step = 0;
            Time = date;
        }

        /// <summary>The game is 1,286 years ahead.</summary>
        public static string FormatDate(DateTime time) => $"{time:d MMM} {time.Year + YearsAhead}";
        #endregion

        #region Speed
        private int step = 1;
        /// <summary>Stopped at zero, real time at one either side of it and faster further out. Backwards below zero.</summary>
        public int Step
        {
            get => step;
            set
            {
                IsLive = false;
                if (!SetProperty(ref step, Math.Clamp(value, -speeds.Length, speeds.Length)))
                    return;

                OnPropertyChanged(nameof(Speed));
                OnPropertyChanged(nameof(SpeedText));
                OnPropertyChanged(nameof(IsPlaying));
                OnPropertyChanged(nameof(TimeText));
                CommandManager.InvalidateRequerySuggested();
            }
        }

        public double Speed => Step == 0 ? 0 : speeds[Math.Abs(Step) - 1].Seconds * Math.Sign(Step);

        /// <summary>The longest it gets, to leave enough room for it.</summary>
        public string LongestSpeedText => GetBackwards(speeds.MaxBy(x => x.Name.Length).Name);

        public string SpeedText => Step == 0 ? Loc.Get("Stopped") : Step < 0 ? GetBackwards(speeds[-Step - 1].Name) : speeds[Step - 1].Name;

        private static string GetBackwards(string speed) => Loc.Format($"{speed}, backwards");

        /// <summary>The orrery clears this when it gets to the last date it can show.</summary>
        public bool IsPlaying
        {
            get => Step != 0;
            set
            {
                if (!value)
                    Step = 0;
            }
        }
        #endregion
    }
}
