using ODMVVM.Helpers;
using System.Windows;
using ToastNotifications.Core;
using ToastNotifications.Position;

namespace ODEliteTracker.Notifications
{
    /// <summary>Shows notifications on a chosen monitor, or on the primary one while that isn't connected.</summary>
    public sealed class MonitorPositionProvider(string monitorId, Corner corner, double offsetX, double offsetY) : IPositionProvider
    {
        public Window? ParentWindow => null;
        public EjectDirection EjectDirection { get; } = corner is Corner.TopLeft or Corner.TopRight ? EjectDirection.ToBottom : EjectDirection.ToTop;

        // Looked up each time, as monitors are moved, changed and switched off while the app is open
        private Rect GetArea() => ScreenHelper.GetScreens().FirstOrDefault(x => x.Id == monitorId)?.WorkArea ?? SystemParameters.WorkArea;

        public Point GetPosition(double actualPopupWidth, double actualPopupHeight)
        {
            var area = GetArea();

            return new Point(
                corner switch
                {
                    Corner.TopLeft or Corner.BottomLeft => area.Left + offsetX,
                    Corner.BottomCenter => area.Left + (area.Width - offsetX - actualPopupWidth) / 2,
                    _ => area.Right - offsetX - actualPopupWidth
                },
                corner is Corner.TopLeft or Corner.TopRight ? area.Top + offsetY : area.Bottom - offsetY - actualPopupHeight);
        }

        //From the offset to the far edge, so a full stack doesn't run on to another screen
        public double GetHeight() => Math.Max(GetArea().Height - Math.Max(offsetY, 0), 0);

        public void Dispose()
        {
        }

#pragma warning disable CS0067
        public event EventHandler? UpdatePositionRequested;
        public event EventHandler? UpdateEjectDirectionRequested;
        public event EventHandler? UpdateHeightRequested;
#pragma warning restore CS0067
    }
}
