using System.Reflection;
using System.Runtime.InteropServices;
using OnyxStudio.Core.Models;

namespace OnyxStudio.Infrastructure;

public static class EnvironmentProbe
{
    public static EnvironmentInfo Capture(string? webView2Version = null)
    {
        var assembly = Assembly.GetEntryAssembly() ?? typeof(EnvironmentProbe).Assembly;
        return new EnvironmentInfo(
            RuntimeInformation.OSDescription,
            RuntimeInformation.ProcessArchitecture.ToString(),
            RuntimeInformation.FrameworkDescription,
            assembly.GetName().Version?.ToString() ?? "0.1.0",
            webView2Version);
    }
}
