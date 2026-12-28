using ODEliteTracker.Localisation;
using ODEliteTracker.Models.Colonisation.Planner;
using ODEliteTracker.Models.Engineering;
using ODMVVM.Services;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace ODEliteTracker.Services
{
    /// <summary>
    /// Makes and opens links that only have an ID, as the build or plan is on our server.
    /// Long links have all of it in them, so they are used when the server can't be reached.
    /// </summary>
    public sealed partial class ShortLinkService(ShareLinkClient client)
    {
        private const int LinksToKeep = 50;
        private static readonly NLog.Logger logger = NLog.LogManager.GetCurrentClassLogger();

        //What has been shared since it started, so that opening a link and then copying it only sends it once
        private readonly Dictionary<(ShareLinkKind, string), string> links = [];

        [GeneratedRegex(@"(?:github\.io/(build|plan)/?(?:index\.html)?#|odet:/*(import|plan)/?\?)s=([A-Za-z0-9]{8})(?![A-Za-z0-9])", RegexOptions.IgnoreCase)]
        private static partial Regex LinkRegex();

        /// <summary>Whether there is a short link in it, which can have other text around it.</summary>
        public static bool HasLink(string? text) => text != null && LinkRegex().IsMatch(text);

        /// <param name="data">What the long link has after its #.</param>
        /// <returns>Null if the server can't be reached.</returns>
        public async Task<string?> CreateAsync(ShareLinkKind kind, string data)
        {
            if (links.TryGetValue((kind, data), out var link))
                return link;

            try
            {
                var id = await client.SaveAsync(kind, data);
                link = $"{(kind == ShareLinkKind.Plan ? ColonyShare.PageUrl : BuildLink.PageUrl)}#s={id}";

                if (links.Count >= LinksToKeep)
                    links.Clear();

                links[(kind, data)] = link;
                return link;
            }
            catch (HttpRequestException ex)
            {
                logger.Warn(ex, "Failed to make a short link");
                return null;
            }
        }

        /// <summary>Gets what a short link is for.</summary>
        /// <returns>
        /// A link with all of it, or what it was given if there is no short link in it.
        /// The text is null if it can't be had, and then there is an error to tell the user.
        /// </returns>
        public async Task<(string? Text, string? Error)> ExpandAsync(string? text)
        {
            if (text == null || LinkRegex().Match(text) is not { Success: true } match)
                return (text, null);

            var kind = (match.Groups[1].Success ? match.Groups[1] : match.Groups[2]).Value.Equals("plan", StringComparison.OrdinalIgnoreCase) ? ShareLinkKind.Plan : ShareLinkKind.Build;

            try
            {
                return await client.GetAsync(kind, match.Groups[3].Value) is { } data
                    ? ($"{BuildLink.Scheme}:{(kind == ShareLinkKind.Plan ? "plan" : "//import")}?data={data}", null)
                    : (null, Loc.Get("There is nothing with that link. Copy all of it, then try again."));
            }
            catch (HttpRequestException ex)
            {
                logger.Warn(ex, "Failed to open a short link");
                return (null, Loc.Get("The server that has it can't be reached. Try again in a few minutes, or ask for the long link or share code."));
            }
        }
    }
}
