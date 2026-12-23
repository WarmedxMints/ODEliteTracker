using ODEliteTracker.Models.Colonisation;
using ODEliteTracker.Models.Colonisation.Planner;
using ODEliteTracker.ViewModels.ModelViews.SystemMap;
using ODMVVM.Colonisation;
using ODMVVM.Services.MessageBox;
using ODMVVM.Views;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace ODEliteTracker.Views.Dialogs
{
    public sealed record SharedBuildRow(string Text, string Status);

    /// <summary>Shows what is in a plan from someone else before anything is changed.</summary>
    public partial class ColonyPlanImportDialog : ODWindowBase
    {
        private const int MaxFileLength = 1024 * 1024;

        private readonly Func<ulong, int> getOwnBuilds;
        private readonly Func<bool, bool> setOpensLinks;

        /// <param name="link">What the app was opened with, or null to ask for a code or file.</param>
        /// <param name="getOwnBuilds">How many builds the user has planned in a system.</param>
        /// <param name="setOpensLinks">Returns what it is afterwards.</param>
        public ColonyPlanImportDialog(string? link, Func<ulong, int> getOwnBuilds, bool opensLinks, Func<bool, bool> setOpensLinks)
        {
            this.getOwnBuilds = getOwnBuilds;
            this.setOpensLinks = setOpensLinks;
            InitializeComponent();
            OpensLinks.IsChecked = opensLinks;

            if (link is null)
            {
                Loaded += (_, _) => Code.Focus();
                return;
            }

            Source.Visibility = Visibility.Collapsed;
            OpensLinks.Visibility = Visibility.Collapsed;
            Read(link);
        }

        /// <summary>Null if it was cancelled.</summary>
        public ColonyPlan? Result { get; private set; }
        /// <summary>Otherwise it is added to the user's own.</summary>
        public bool IsReplacing { get; private set; }

        private ColonyPlan? plan;

        internal void Read(string? text)
        {
            plan = ColonyShare.Read(text, out var leftOut, out var error);
            if (plan is not null && ClosedSystems.Contains(plan.SystemAddress))
            {
                error = $"Nothing can be built in {plan.SystemName}: {ClosedSystems.GetDescription(plan.SystemAddress).ToLowerInvariant()}.";
                plan = null;
            }

            Message.Text = plan is not null || string.IsNullOrWhiteSpace(text) ? string.Empty : error;
            Message.Visibility = Message.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Preview.Visibility = plan is null ? Visibility.Collapsed : Visibility.Visible;
            Add.IsEnabled = plan is not null;

            var own = plan is null ? 0 : getOwnBuilds(plan.SystemAddress);
            Add.Content = own > 0 ? "Add to My Plan" : "Import";
            Replace.Visibility = own > 0 ? Visibility.Visible : Visibility.Collapsed;

            if (plan is null)
                return;

            PlanSystem.Text = plan.SystemName;
            Summary.Text = GetSummary(plan, leftOut);
            Builds.ItemsSource = plan.Builds.Select((x, i) => new SharedBuildRow(GetText(x, i + 1), ColonyBuildVM.StatusChoices.First(y => y.Status == x.Status).Name)).ToList();
            Existing.Text = own == 0
                ? string.Empty
                : $"You already have {Count(own, "build")} planned here. Adding keeps them, and leaves out any that are the same.";
            Existing.Visibility = own == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private static string GetSummary(ColonyPlan plan, int leftOut)
        {
            var built = plan.Builds.Count(x => x.Status == ColonyBuildStatus.Built);
            var slots = plan.OrbitalSlots.Keys.Union(plan.SurfaceSlots.Keys).Count();
            var parts = new List<string> { Count(plan.Builds.Count, "build") };

            if (built > 0)
                parts.Add($"{built} already built");
            if (slots > 0)
                parts.Add($"slots for {(slots == 1 ? "1 body" : $"{slots} bodies")}");
            if (leftOut > 0)
                parts.Add($"{leftOut} left out as this version doesn't know {(leftOut == 1 ? "it" : "them")}");

            return string.Join(", ", parts);
        }

        private static string GetText(ColonyPlanBuild build, int number)
        {
            var body = build.BodyId is { } id ? build.BodyName ?? $"Body {id}" : ColonyBuildVM.UnknownLocation;
            return $"{number}. {(build.Name.Length > 0 ? $"{build.Name}, {build.Type}" : build.Type)}, {body}";
        }

        private static string Count(int number, string name) => number == 1 ? $"1 {name}" : $"{number} {name}s";

        private void Code_TextChanged(object sender, TextChangedEventArgs e) => Read(Code.Text);

        private void OpenFile_Click(object sender, RoutedEventArgs e)
        {
            if (ODDialogService.OpenFileDialog("Import Colony Plan", "json", "Json File|*.json") is not { Length: > 0 } filename)
                return;

            // This reads the empty box, so it has to be first
            Code.Clear();
            ReadFile(filename);
        }

        internal void ReadFile(string filename)
        {
            try
            {
                // Something that size isn't a plan, and could take a long time to read
                Read(new FileInfo(filename).Length > MaxFileLength ? "?" : File.ReadAllText(filename));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Read(null);
                Message.Text = "That file could not be read.";
                Message.Visibility = Visibility.Visible;
            }
        }

        private void OpensLinks_Click(object sender, RoutedEventArgs e) => OpensLinks.IsChecked = setOpensLinks(OpensLinks.IsChecked == true);

        private void Add_Click(object sender, RoutedEventArgs e) => Choose(false);
        private void Replace_Click(object sender, RoutedEventArgs e) => Choose(true);

        private void Choose(bool replace)
        {
            IsReplacing = replace;
            Result = plan;
            Close();
        }
    }
}
