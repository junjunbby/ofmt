using System.Reflection;
using System.Runtime.InteropServices;
using Ofmt.Core.Models;

namespace Ofmt.Infrastructure;

public static class EnvironmentProbe
{
    public static EnvironmentInfo Capture(string? webView2Version = null)
    {
        var assembly = Assembly.GetEntryAssembly() ?? typeof(EnvironmentProbe).Assembly;
        return new EnvironmentInfo(
            RuntimeInformation.OSDescription,
            RuntimeInformation.ProcessArchitecture.ToString(),
            RuntimeInformation.FrameworkDescription,
            assembly.GetName().Version?.ToString() ?? "0.3.0",
            webView2Version);
    }
}
