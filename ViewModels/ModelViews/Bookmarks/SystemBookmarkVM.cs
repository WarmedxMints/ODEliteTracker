using ODEliteTracker.Models.Bookmarks;
using ODEliteTracker.Models.Galaxy;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODMVVM.ViewModels;
using System.Collections.ObjectModel;

namespace ODEliteTracker.ViewModels.ModelViews.Bookmarks
{
    public record BookmarkBody(int ID, string Name, string LocalName);
    public sealed class SystemBookmarkVM : ODObservableObject
    {
        public SystemBookmarkVM(SystemBookmark bookmark, StarSystem? system)
        { 
            Address = bookmark.Address;
            Name = bookmark.Name;
            X = bookmark.X;
            Y = bookmark.Y;
            Z = bookmark.Z;
            notes = bookmark.Notes ?? string.Empty;
            Bookmarks = [.. bookmark.Bookmarks.Select(x => new BookmarkVM(x))];
            List<BookmarkBody> bodies = [];
            if (system != null)
            {
                bodies.AddRange(system.Bodies.Where(x => x.Value.IsPlanet).Select(x => new BookmarkBody(x.Value.BodyId, x.Value.BodyName, x.Value.BodyNameLocal)));
            }

            foreach (var mark in Bookmarks)
            {
                var known = bodies.FirstOrDefault(x => x.ID == mark.BodyId);

                if (known != null)
                    continue;

                bodies.Add(new(mark.BodyId, mark.BodyName, mark.BodyNameLocal));
            }
            bodies.Sort((x,y) => x.ID.CompareTo(y.ID));
            Bodies = [.. bodies];
        }

        public SystemBookmarkVM(StarSystem system)
        {
            Address = system.Address;
            Name = system.Name;
            X = system.Position.X; 
            Y = system.Position.Y;
            Z = system.Position.Z;
            notes = string.Empty;
            Bookmarks = [];
            Bodies = [.. system.Bodies.Where(x => x.Value.IsPlanet).OrderBy(x => x.Key).Select(x => new BookmarkBody(x.Value.BodyId, x.Value.BodyName, x.Value.BodyNameLocal))];
        }

        public ulong Address { get; }
        public string Name { get; }
        public double X { get; }
        public string XString => X.ToString("N3");
        public double Y { get; }
        public string YString => Y.ToString("N3");
        public double Z { get; }
        public string ZString => Z.ToString("N3");

        private string notes;
        public string Notes
        {
            get => notes;
            set
            {
                notes = value;
                OnPropertyChanged(nameof(Notes));
            }
        }

        public ObservableCollection<BookmarkVM> Bookmarks { get; }
        public ObservableCollection<BookmarkBody> Bodies { get; } = [];
        public string? EdsmUrl { get; internal set; }
    }
}
