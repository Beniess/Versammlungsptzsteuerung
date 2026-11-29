using Microsoft.UI.Xaml;

namespace CameraControl_WinUI;

internal static class WindowBranding
{
    private static readonly Lazy<string?> IconPath = new(FindIcon);

    internal static void ApplyIcon(Window window)
    {
        if (IconPath.Value is { } path) window.AppWindow.SetIcon(path);
    }

    private static string? FindIcon()
    {
        var roots = new List<string> { AppContext.BaseDirectory };
        if (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") is string searchDirectories)
            roots.AddRange(searchDirectories.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        foreach (string root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string icon = Path.Combine(root, "Assets", "AppIcon.ico");
            if (File.Exists(icon)) return icon;
        }
        return null;
    }
}
