using ODEliteTracker.Localisation;
using ODMVVM.Commands;
using ODMVVM.ViewModels;
using System.Globalization;
using System.Windows.Input;

namespace ODEliteTracker.ViewModels.ModelViews.SystemMap
{
    /// <summary>One box of the date picker, with its own up and down.</summary>
    public sealed class DatePartVM : ODObservableObject
    {
        public DatePartVM(string name, double width, Action<int> step, Action textChanged)
        {
            Name = name;
            Width = width;
            this.textChanged = textChanged;
            MoreCommand = new ODRelayCommand(_ => step(1));
            LessCommand = new ODRelayCommand(_ => step(-1));
        }

        private readonly Action textChanged;

        public string Name { get; }
        public double Width { get; }
        public ICommand MoreCommand { get; }
        public ICommand LessCommand { get; }

        private string text = string.Empty;
        public string Text
        {
            get => text;
            set
            {
                if (SetProperty(ref text, value))
                    textChanged();
            }
        }
    }

    /// <summary>A day on the calendar. The gaps before the first of the month have no number.</summary>
    public sealed record CalendarDay(int? Number, bool IsSelected)
    {
        public bool IsDay => Number is not null;
    }

    /// <summary>
    /// Picks a game date and time. Stepping a part or clicking a day goes there straight away, so the orrery can be watched.
    /// What has been typed waits for Go.
    /// </summary>
    public sealed class GameDatePickerVM : ODObservableObject
    {
        // The years the orrery can show, as ours
        private const int FirstYear = 2;
        private const int LastYear = 7999;
        private const int CalendarCells = 42;

        private readonly Func<DateTime> getTime;
        private readonly Action<DateTime> goTo;
        private bool isFilling;

        public GameDatePickerVM(Func<DateTime> getTime, Action<DateTime> goTo)
        {
            this.getTime = getTime;
            this.goTo = goTo;

            Day = Create(Loc.Get("Day"), 44, (x, amount) => x.AddDays(amount));
            Month = Create(Loc.Get("Month"), 60, (x, amount) => x.AddMonths(amount));
            Year = Create(Loc.Get("Year"), 66, (x, amount) => x.AddYears(amount));
            Hour = Create(Loc.Get("Hour"), 44, (x, amount) => x.AddHours(amount));
            Minute = Create(Loc.Get("Minute"), 44, (x, amount) => x.AddMinutes(amount));

            OpenCommand = new ODRelayCommand(_ => Open());
            GoCommand = new ODRelayCommand(_ => Go());
            CloseCommand = new ODRelayCommand(_ => IsOpen = false);
            DayCommand = new ODRelayCommand(x => PickDay(x as CalendarDay));

            DatePartVM Create(string name, double width, Func<DateTime, int, DateTime> change) => new(name, width, x => Step(change, x), OnDateChanged);
        }

        public ICommand OpenCommand { get; }
        public ICommand GoCommand { get; }
        public ICommand CloseCommand { get; }
        public ICommand DayCommand { get; }

        public DatePartVM Day { get; }
        public DatePartVM Month { get; }
        public DatePartVM Year { get; }
        public DatePartVM Hour { get; }
        public DatePartVM Minute { get; }

        private bool isOpen;
        public bool IsOpen { get => isOpen; set => SetProperty(ref isOpen, value); }

        private string problem = string.Empty;
        public string Problem { get => problem; private set => SetProperty(ref problem, value); }

        /// <summary>The days we play on. The game keeps our calendar and only changes the year.</summary>
        public IReadOnlyList<string> WeekDays { get; } = CreateWeekDays();

        private IReadOnlyList<CalendarDay> days = [];
        public IReadOnlyList<CalendarDay> Days { get => days; private set => SetProperty(ref days, value); }

        private string localTime = string.Empty;
        /// <summary>When it is for the user, in our years. Empty while what is typed isn't a date.</summary>
        public string LocalTime { get => localTime; private set => SetProperty(ref localTime, value); }

        private void Open()
        {
            Fill(getTime());
            Problem = string.Empty;
            IsOpen = true;
        }

        private void Fill(DateTime date)
        {
            isFilling = true;
            Day.Text = $"{date.Day}";
            // Some regions have a calendar with other months
            var month = $"{date:MMM}";
            Month.Text = FindMonth(month) == date.Month ? month : $"{date.Month}";
            Year.Text = $"{date.Year + OrreryTimeVM.YearsAhead}";
            Hour.Text = $"{date:HH}";
            Minute.Text = $"{date:mm}";
            isFilling = false;
            OnDateChanged();
        }

        private void OnDateChanged()
        {
            if (isFilling)
                return;

            LocalTime = FindDate(out var date).Length == 0 ? $"{date.ToLocalTime():dd MMM yyyy  HH:mm}" : string.Empty;
            UpdateCalendar();
        }

        private void Go()
        {
            Problem = FindDate(out var date);
            if (Problem.Length > 0)
                return;

            goTo(date);
            IsOpen = false;
        }

        private void Step(Func<DateTime, int, DateTime> change, int amount)
        {
            Problem = FindDate(out var date);
            if (Problem.Length > 0)
                return;

            var changed = change(date, amount);
            if (changed.Year is >= FirstYear and <= LastYear)
                Show(changed);
        }

        private void PickDay(CalendarDay? day)
        {
            if (day?.Number is not { } number)
                return;

            Day.Text = $"{number}";
            Problem = FindDate(out var date);
            if (Problem.Length == 0)
                Show(date);
        }

        private void Show(DateTime date)
        {
            Fill(date);
            goTo(date);
        }

        #region Calendar
        private static List<string> CreateWeekDays()
        {
            var format = CultureInfo.CurrentCulture.DateTimeFormat;
            return [.. Enumerable.Range(0, 7).Select(x => format.ShortestDayNames[((int)format.FirstDayOfWeek + x) % 7])];
        }

        /// <summary>Follows what is typed, once the month and year make sense.</summary>
        private void UpdateCalendar()
        {
            if (FindYear() is not { } year || FindMonth(Month.Text) is not { } month)
                return;

            var gaps = ((int)new DateTime(year, month, 1).DayOfWeek - (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek + 7) % 7;
            var count = DateTime.DaysInMonth(year, month);
            var selected = TryParse(Day.Text, 1, count, out var day) ? day : 0;
            // Always six weeks, so the picker stays the same size
            Days = [.. Enumerable.Range(1 - gaps, CalendarCells).Select(x => new CalendarDay(x >= 1 && x <= count ? x : null, x == selected))];
        }
        #endregion

        #region Reading the boxes
        /// <summary>Gives what is wrong with it, or nothing.</summary>
        private string FindDate(out DateTime date)
        {
            date = default;

            if (FindYear() is not { } year)
                return Loc.Format($"The year has to be from {FirstYear + OrreryTimeVM.YearsAhead} to {LastYear + OrreryTimeVM.YearsAhead}");
            if (FindMonth(Month.Text) is not { } month)
                return Loc.Get("The month has to be a name or a number");
            // Its leap years are ours too
            var count = DateTime.DaysInMonth(year, month);
            if (!TryParse(Day.Text, 1, count, out var day))
                return Loc.Format($"The day has to be from 1 to {count}");
            if (!TryParse(Hour.Text, 0, 23, out var hour) || !TryParse(Minute.Text, 0, 59, out var minute))
                return Loc.Get("The time has to be from 00:00 to 23:59");

            date = new(year, month, day, hour, minute, 0, DateTimeKind.Utc);
            return string.Empty;
        }

        /// <summary>Ours, not the game's.</summary>
        private int? FindYear()
        {
            return TryParse(Year.Text, FirstYear + OrreryTimeVM.YearsAhead, LastYear + OrreryTimeVM.YearsAhead, out var year) ? year - OrreryTimeVM.YearsAhead : null;
        }

        private static bool TryParse(string text, int lowest, int highest, out int value)
        {
            return int.TryParse(text, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out value) && value >= lowest && value <= highest;
        }

        private static int? FindMonth(string text)
        {
            if (TryParse(text, 1, 12, out var number))
                return number;

            var name = text.Trim().TrimEnd('.');
            var format = CultureInfo.CurrentCulture.DateTimeFormat;

            // What the box is filled with, which is only two letters in some languages
            var month = Array.FindIndex(format.AbbreviatedMonthNames, 0, 12, x => x.TrimEnd('.').Equals(name, StringComparison.CurrentCultureIgnoreCase));
            // Three letters are enough to tell them apart in English, and other languages can need more
            if (month < 0 && name.Length >= 3)
                month = Array.FindIndex(format.MonthNames, 0, 12, x => x.StartsWith(name, StringComparison.CurrentCultureIgnoreCase));
            return month < 0 ? null : month + 1;
        }
        #endregion
    }
}
