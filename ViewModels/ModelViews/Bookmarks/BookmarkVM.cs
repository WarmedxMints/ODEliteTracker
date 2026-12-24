using ODEliteTracker.Models.Bookmarks;
using ODEliteTracker.ViewModels.ModelViews.Galaxy;
using ODMVVM.ViewModels;
using System.Globalization;

namespace ODEliteTracker.ViewModels.ModelViews.Bookmarks
{
    public class BookmarkVM : ODObservableObject
    {
        public BookmarkVM(Bookmark bookmark)
        {
            Id = bookmark.Id;
            BodyId = bookmark.BodyId;
            bodyName = bookmark.BodyName;
            bodyNameLocal = bookmark.BodyNameLocal;
            BookmarkName = bookmark.BookMarkName;
            Description = bookmark.Description;
            Latitude = bookmark.Latitude;
            latString = bookmark.Latitude.ToString(CultureInfo.InvariantCulture);
            Longitude = bookmark.Longitude;
            lonString = bookmark.Longitude.ToString(CultureInfo.InvariantCulture);
        }

        public BookmarkVM(SystemBodyVM body, double lon, double lat)
        {
            Id = -1;
            BodyId = body.BodyID;
            bodyName = body.BodyName;
            bodyNameLocal = body.BodyNameLocal;
            Latitude = lat;
            latString = lat.ToString(CultureInfo.InvariantCulture);
            Longitude = lon;
            lonString = lon.ToString(CultureInfo.InvariantCulture);
        }

        public BookmarkVM(BookmarkBody selectedBody)
        {
            Id = -1;
            bodyID = selectedBody.ID;
            bodyNameLocal = selectedBody.LocalName;
            bodyName = selectedBody.Name;
        }

        public BookmarkVM(BookmarkVM bookmark)
        {
            Id = bookmark.Id;
            BodyId = bookmark.BodyId;
            bodyName = bookmark.BodyName;
            bodyNameLocal = bookmark.BodyNameLocal;
            BookmarkName = bookmark.BookmarkName;
            Description = bookmark.Description;
            Latitude = bookmark.Latitude;
            latString = bookmark.Latitude.ToString(CultureInfo.InvariantCulture);
            Longitude = bookmark.Longitude;
            lonString = bookmark.Longitude.ToString(CultureInfo.InvariantCulture);
            CloneOf = bookmark;
        }

        public int Id { get; set; }

        private int bodyID;
        public int BodyId
        {
            get => bodyID;
            set
            {
                bodyID = value;
                OnPropertyChanged(nameof(BodyId));
            }
        }

        private string bodyName;
        public string BodyName
        {
            get => bodyName;
            set
            {
                bodyName = value;
                OnPropertyChanged(nameof(BodyName));
            }
        }

        private string bodyNameLocal;
        public string BodyNameLocal
        {
            get => bodyNameLocal;
            set
            {
                bodyNameLocal = value;
                OnPropertyChanged(nameof(BodyNameLocal));
            }

        }

        private string? bookmarkName;
        public string? BookmarkName
        {
            get => bookmarkName;
            set
            {
                bookmarkName = value;
                OnPropertyChanged(nameof(BookmarkName));
            }
        }

        private string? description;
        public string? Description
        {
            get => description;
            set
            {
                description = value;
                OnPropertyChanged(nameof(Description));
            }
        }

        private double latitude;
        public double Latitude
        {
            get => latitude;
            set
            {
                latitude = value;
                OnPropertyChanged(nameof(Latitude));
            }
        }

        private bool validLat = true;
        public bool ValidLat
        {
            get => validLat;
            set
            {
                validLat = value;
                OnPropertyChanged(nameof(ValidLat));
            }
        }

        private string latString = string.Empty;
        public string LatString
        {
            get => latString;
            set
            {
                latString = value;
                if (double.TryParse(value, CultureInfo.InvariantCulture, out var lat))
                {
                    ValidLat = lat >= -90 && lat <= 90;
                    latitude = lat;
                }
                OnPropertyChanged(nameof(LatString));
            }
        }

        private double longitude;
        public double Longitude
        {
            get => longitude;
            set
            {
                longitude = value;
                OnPropertyChanged(nameof(Longitude));
            }
        }

        private bool validLon = true;
        public bool ValidLon
        {
            get => validLon;
            set
            {
                validLon = value;
                OnPropertyChanged(nameof(ValidLon));
            }

        }

        private string lonString = string.Empty;
        public string LonString
        {
            get => lonString;
            set
            {
                lonString = value;
                if (double.TryParse(value, CultureInfo.InvariantCulture, out var lon))
                {
                    ValidLon = lon <= 180 && lon >= -180;
                    longitude = lon;
                }
                OnPropertyChanged(nameof(LonString));
            }
        }

        public BookmarkVM? CloneOf { get; set; }
        internal BookmarkVM? Clone()
        {
            return new BookmarkVM(this);
        }

        internal void UpdateClone()
        {
            if (CloneOf == null)
                return;

            CloneOf.Id = Id;
            CloneOf.BodyId = BodyId;
            CloneOf.bodyName = BodyName;
            CloneOf.bodyNameLocal = BodyNameLocal;
            CloneOf.BookmarkName = BookmarkName;
            CloneOf.Description = Description;
            CloneOf.Latitude = Latitude;
            CloneOf.latString = Latitude.ToString(CultureInfo.InvariantCulture);
            CloneOf.Longitude = Longitude;
            CloneOf.lonString = Longitude.ToString(CultureInfo.InvariantCulture);
        }
    }
}