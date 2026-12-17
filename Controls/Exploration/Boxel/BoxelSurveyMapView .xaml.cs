using ODEliteTracker.ViewModels.ModelViews.Exploration;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ODEliteTracker.Controls.Exploration.Boxel
{
    /// <summary>
    /// Interaction logic for BoxelSurveyMapView .xaml
    /// </summary>
    public partial class BoxelSurveyMapView : UserControl
    {
        public BoxelSurveyMapView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                if (RightDrawerToggle.IsChecked != true)
                    AnimateRightDrawer(false, animate: false);
            };
            RightDrawerBorder.SizeChanged += (_, _) =>
            {
                if (RightDrawerToggle.IsChecked != true)
                    AnimateRightDrawer(false, animate: false);
            };

            // DirectX renderer couldn't start (typically Wine/Proton missing native d3dcompiler_47): fall back to 2D.
            // The 3D control keeps showing an explanation if the user switches back to 3D.
            SurveyMap3D.RenderFailed += (_, _) =>
            {
                if (DataContext is BoxelMapContainer { ThreeDMap: true } vm)
                    vm.ThreeDMap = false;
            };
        }

        private void ResetZoom_Click(object sender, RoutedEventArgs e)
        {
            if (SurveyMap2D?.CurrentBoxel is { } boxel)
                SurveyMap2D.ZoomToBoxel(boxel);
        }

        private void StarListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ListBox { SelectedItem: not null } listBox)
            {
                listBox.ScrollIntoView(listBox.SelectedItem);
            }
        }

        private void DefaultCam(object sender, RoutedEventArgs e)
        {
            SurveyMap3D.ResetCamera();
            ResetViewToggle.ClosePopup();
        }
        /*  • Default 3D Isometric: ResetCamera() (38° left, 24° elevated, 4.6× distance)
            • Top-Down (Galactic Plane / X-Z): ResetCamera(yawDegrees: 0, pitchDegrees: 89.9, distanceMultiplier: 4.2)
            • Front (South / X-Y): ResetCamera(yawDegrees: 0, pitchDegrees: 0, distanceMultiplier: 4.0)
            • Side (West / Z-Y): ResetCamera(yawDegrees: 90, pitchDegrees: 0, distanceMultiplier: 4.0)
            • Rear-Right 3/4: ResetCamera(yawDegrees: -142, pitchDegrees: 24, distanceMultiplier: 4.6)*/
        private void RearRightCam(object sender, RoutedEventArgs e)
        {
            SurveyMap3D.ResetCamera(-142, 25, 3);
            ResetViewToggle.ClosePopup();
        }

        private void LeftSideCam(object sender, RoutedEventArgs e)
        {
            SurveyMap3D.ResetCamera(90, 0, 2.5);
            ResetViewToggle.ClosePopup();
        }

        private void RightSideCam(object sender, RoutedEventArgs e)
        {
            SurveyMap3D.ResetCamera(-90, 0, 2.5);
            ResetViewToggle.ClosePopup();
        }

        private void FrontCam(object sender, RoutedEventArgs e)
        {
            SurveyMap3D.ResetCamera(0, 0, 2.5);
            ResetViewToggle.ClosePopup();
        }

        private void TopDownCam(object sender, RoutedEventArgs e)
        {
            SurveyMap3D.ResetCamera(0, 89.9, 2.5);
            ResetViewToggle.ClosePopup();
        }

        private void OnRightDrawerToggled(object sender, RoutedEventArgs e)
        {
            AnimateRightDrawer(RightDrawerToggle.IsChecked == true, animate: true);
        }

        private void AnimateRightDrawer(bool isOpen, bool animate)
        {
            if (RightDrawerBorder is null || RightDrawerTranslate is null)
                return;

            double targetX = isOpen ? 0.0 : RightDrawerBorder.ActualWidth;

            if (!animate)
            {
                RightDrawerTranslate.BeginAnimation(TranslateTransform.XProperty, null);
                RightDrawerTranslate.X = targetX;
                RightDrawerBorder.IsHitTestVisible = isOpen;
                return;
            }

            RightDrawerBorder.IsHitTestVisible = isOpen;
            var anim = new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(240))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            RightDrawerTranslate.BeginAnimation(TranslateTransform.XProperty, anim);
        }
    }
}