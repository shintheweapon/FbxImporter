using System.Reflection;

namespace FbxImporter.Util;

/// <summary>
/// The app's version as shown to the user. It comes from FbxImporterVersion in Directory.Build.props, which the build
/// writes into the assembly's informational version, followed by "+" and the commit.
/// </summary>
public static class AppVersion
{
    /// <summary>The version without the commit, or an empty string when the assembly carries none.</summary>
    public static string Current => Display(typeof(AppVersion).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>The text before any "+", which the build adds before the commit.</summary>
    public static string Display(string? informational)
    {
        if (string.IsNullOrEmpty(informational)) return "";
        int plus = informational.IndexOf('+');
        return plus < 0 ? informational : informational[..plus];
    }
}
