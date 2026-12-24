using System.IO;
using System.Text;

namespace ODEliteTracker.Services.CommanderLogs
{
    /// <summary>
    /// Reads the journal files of one session, carrying on from where it stopped each time.
    /// The files are used as the database leaves out what the commander targets, which has the ranks.
    /// </summary>
    public sealed class SessionJournal(string folder, string filename)
    {
        private readonly string prefix = GetSession(filename);
        private readonly List<byte> unfinished = [];
        private string current = string.Empty;
        private long position;

        /// <summary>The game starts another part when a file gets long. This is the name without the part.</summary>
        public static string GetSession(string filename)
        {
            var end = filename.LastIndexOf('.');
            end = end > 0 ? filename.LastIndexOf('.', end - 1) : -1;
            return end > 0 ? filename[..(end + 1)] : filename;
        }

        public bool Contains(string name) => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

        /// <returns>The lines added since the last time, or null if there are no files.</returns>
        public List<string>? ReadNew()
        {
            if (!Directory.Exists(folder))
                return null;

            var files = Directory.GetFiles(folder, prefix + "*.log").OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            if (files.Count == 0)
                return null;

            var lines = new List<string>();
            foreach (var file in files.Where(x => string.Compare(x, current, StringComparison.OrdinalIgnoreCase) >= 0))
            {
                if (!file.Equals(current, StringComparison.OrdinalIgnoreCase))
                {
                    current = file;
                    position = 0;
                    unfinished.Clear();
                }
                Read(file, lines);
            }
            return lines;
        }

        private void Read(string file, List<string> lines)
        {
            // The game has it open
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length <= position)
                return;

            stream.Seek(position, SeekOrigin.Begin);
            using var added = new MemoryStream();
            stream.CopyTo(added);
            position += added.Length;

            unfinished.AddRange(added.ToArray());
            // The end can be half a line, if the game is still writing it
            var end = unfinished.LastIndexOf((byte)'\n');
            if (end < 0)
                return;

            var text = Encoding.UTF8.GetString([.. unfinished.Take(end)]);
            unfinished.RemoveRange(0, end + 1);
            lines.AddRange(text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }
    }
}
