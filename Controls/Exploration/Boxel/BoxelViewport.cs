using HelixToolkit.SharpDX.Render;
using HelixToolkit.Wpf.SharpDX;
using HelixToolkit.Wpf.SharpDX.Controls;
using NLog;
using SharpDX.Direct3D11;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ODEliteTracker.Controls.Exploration.Boxel
{
    /// <summary>
    /// Helix hands its Direct3D 11 picture to WPF through a texture shared with Direct3D 9. Under Wine and Proton that
    /// can leave the map black, so there the finished picture is copied into a normal bitmap instead.
    /// Nothing changes on Windows.
    /// </summary>
    public sealed class BoxelViewport : Viewport3DX
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        /// <summary>Copy the picture rather than share it.</summary>
        public static bool CopyFrames { get; set; } = IsWine();

        private Image? canvas;
        private WriteableBitmap? bitmap;
        private Texture2D? staging;
        private bool copyFailed;
        private bool logged;

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            if (!CopyFrames || RenderHost is not DX11ImageSourceRenderHost host
                || GetTemplateChild("PART_Canvas") is not ContentPresenter { Content: Image image })
                return;

            // Detach the Direct3D 9 hand over before the first frame. If Helix ever renames these it is left as it was
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var newTexture = typeof(DX11RenderHostBase).GetField("OnNewRenderTargetTexture", flags);
            var hasBackBuffer = typeof(DX11ImageSourceRenderHost).GetField("hasBackBuffer", flags);
            if (newTexture is null || hasBackBuffer is null)
            {
                logger.Warn("3D boxel map: could not switch to copying frames");
                return;
            }

            newTexture.SetValue(host, null);
            canvas = image;
            // An image without a picture has no size, and Helix draws nothing until it has one
            image.Source = new WriteableBitmap(1, 1, 96, 96, PixelFormats.Bgr32, null);
            host.Rendered += (_, _) =>
            {
                // Without this Helix skips its own tidying up after each frame
                hasBackBuffer.SetValue(host, true);
                CopyFrame(host);
            };
            Unloaded += (_, _) => ReleaseStaging();
        }

        private void CopyFrame(DX11ImageSourceRenderHost host)
        {
            if (copyFailed || canvas is null || host.RenderBuffer?.BackBuffer?.Resource is not Texture2D source || source.IsDisposed)
                return;

            try
            {
                var description = source.Description;
                var device = source.Device;

                if (staging is null || staging.Description.Width != description.Width || staging.Description.Height != description.Height
                    || staging.Device.NativePointer != device.NativePointer)
                {
                    ReleaseStaging();
                    description.Usage = ResourceUsage.Staging;
                    description.BindFlags = BindFlags.None;
                    description.CpuAccessFlags = CpuAccessFlags.Read;
                    description.OptionFlags = ResourceOptionFlags.None;
                    staging = new Texture2D(device, description);
                }

                if (bitmap is null || bitmap.PixelWidth != description.Width || bitmap.PixelHeight != description.Height)
                {
                    bitmap = new WriteableBitmap(description.Width, description.Height, 96, 96, PixelFormats.Bgr32, null);
                    canvas.Source = bitmap;
                }

                var context = device.ImmediateContext;
                context.CopyResource(source, staging);
                var data = context.MapSubresource(staging, 0, MapMode.Read, MapFlags.None);
                try
                {
                    bitmap.WritePixels(new Int32Rect(0, 0, description.Width, description.Height),
                        data.DataPointer, data.RowPitch * description.Height, data.RowPitch);
                }
                finally
                {
                    context.UnmapSubresource(staging, 0);
                }

                if (!logged)
                {
                    logged = true;
                    LogFirstFrame();
                }
            }
            catch (Exception ex)
            {
                copyFailed = true;
                logger.Error(ex, "3D boxel map: copying a frame failed");
            }
        }

        // Tells a blank picture from one that is lost later, as this can only be seen on the user's machine
        private void LogFirstFrame()
        {
            var row = new int[bitmap!.PixelWidth];
            var colours = new HashSet<int>();
            for (var y = 0; y < bitmap.PixelHeight; y += 4)
            {
                bitmap.CopyPixels(new Int32Rect(0, y, row.Length, 1), row, row.Length * 4, 0);
                foreach (var pixel in row)
                    colours.Add(pixel & 0xFFFFFF);
            }
            logger.Info($"3D boxel map: copying frames, {bitmap.PixelWidth} x {bitmap.PixelHeight}, {colours.Count} colours, corner {row[0] & 0xFFFFFF:X6}");
        }

        private void ReleaseStaging()
        {
            staging?.Dispose();
            staging = null;
        }

        private static bool IsWine()
        {
            return NativeLibrary.TryLoad("ntdll.dll", out var ntdll) && NativeLibrary.TryGetExport(ntdll, "wine_get_version", out _);
        }
    }
}
