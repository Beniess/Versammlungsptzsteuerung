using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace CameraControl_WinUI;

public sealed partial class MainWindow
{
    private const double MinimumLabeledNavigationWidth = 800;
    private bool refreshTitleBarRegions = true;

    private void InitializeTitleBar()
    {
        WindowBranding.ApplyIcon(this);
        if (!AppWindowTitleBar.IsCustomizationSupported()) return;

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(MainTitleBar);
    }

    private void UpdateTitleBarLabels(double width)
    {
        var visibility = width >= MinimumLabeledNavigationWidth ? Visibility.Visible : Visibility.Collapsed;
        if (PositionsLabel is null || PositionsLabel.Visibility == visibility) return;
        PositionsLabel.Visibility = visibility;
        ControlLabel.Visibility = visibility;
        SettingsLabel.Visibility = visibility;
        PreviewLabel.Visibility = visibility;
    }

    private void OnTitleBarCommandsSizeChanged(object sender, SizeChangedEventArgs args) => refreshTitleBarRegions = true;

    private void OnTitleBarContentLayoutUpdated(object? sender, object args)
    {
        if (Root.XamlRoot is not { } root || !TitleBarContentHost.IsLoaded) return;

        var left = TitleBarContentHost.TransformToVisual(Root).TransformPoint(default).X;
        var rightInset = ExtendsContentIntoTitleBar ? AppWindow.TitleBar.RightInset / root.RasterizationScale : 0;
        var dragReserve = (double)MainTitleBar.Resources["TitleBarMinDragRegionWidth"];
        var available = Math.Max(0, Math.Floor(Root.ActualWidth - left - rightInset - dragReserve - 2));
        if (TitleBarContentHost.Width != available)
        {
            TitleBarContentHost.Width = available;
            refreshTitleBarRegions = true;
            return;
        }

        var commandsWidth = TitleBarCommands.ActualWidth;
        if (commandsWidth == 0) return;
        var centered = (Root.ActualWidth - commandsWidth) / 2 - left;
        var offset = Math.Floor(Math.Clamp(centered, 0, Math.Max(0, available - commandsWidth)));
        if (TitleBarCommandsOffset.X != offset)
        {
            TitleBarCommandsOffset.X = offset;
            refreshTitleBarRegions = true;
        }

        if (refreshTitleBarRegions && ExtendsContentIntoTitleBar)
        {
            refreshTitleBarRegions = false;
            MainTitleBar.RecomputeDragRegions();
        }
    }
}
