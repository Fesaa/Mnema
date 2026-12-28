using System;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Mnema.Common;

public static class BuildInfo
{
    private static readonly Assembly TargetAssembly = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();

    public static readonly Version Version = Version.Parse(TargetAssembly.GetName().Version?.ToString(3) ?? "0.0.0");
    public static string AppName { get; } = TargetAssembly.GetName().Name ?? "Mnema";

    public static string AppIdentifier { get; } = $"{AppName}/{Version}";

    public static string FrameworkDescription { get; } = RuntimeInformation.FrameworkDescription;

    public static bool IsDocker { get; } = Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true";
}
