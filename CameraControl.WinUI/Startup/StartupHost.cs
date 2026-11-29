using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using CameraControl.AppCore.Deployment;
using CameraControl_WinUI.Deployment;

namespace CameraControl_WinUI.Startup;

internal static class StartupHost
{
    internal static ReleaseVersion ReadVersion(string processPath)
    {
        string path = DeploymentScope.Absolute(processPath);
        if (!string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Der Start erfordert die veröffentlichte Host-EXE.");
        DeploymentScope.CheckPath(path);
        FileVersionInfo metadata = FileVersionInfo.GetVersionInfo(path);
        return ReleaseVersion.Parse(string.Create(CultureInfo.InvariantCulture,
            $"{metadata.FileMajorPart}.{metadata.FileMinorPart}.{metadata.FileBuildPart}.{metadata.FilePrivatePart}"));
    }

    internal static void SetAppIdentity(string identity)
    {
        int result = SetCurrentProcessExplicitAppUserModelID(identity);
        if (result < 0) Marshal.ThrowExceptionForHR(result);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);
}
