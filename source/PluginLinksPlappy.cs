using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin;

namespace GrabbySlappy;

// (fork) Plappy: the library of partner animations, by its name on the installer - Plappy4ALL since 1.0.4 - or the original's.
internal sealed partial class PluginLinksPlappy {
    internal const string Plappy4All = "Plappy4ALL", Original = "Plappy";

    /// <summary>The installed one, the running one first: either name.</summary>
    internal static IExposedPlugin? Installed(IEnumerable<IExposedPlugin> all) =>
        all.Where(p => p.InternalName == Plappy4All || p.InternalName == Original).OrderByDescending(p => p.IsLoaded).ThenByDescending(p => p.InternalName == Plappy4All).FirstOrDefault();

    /// <summary>The command that opens its library: "/plap" for Plappy4ALL, "/plappy" for the original.</summary>
    internal static string CommandFor(string internalName) => internalName == Original ? "/plappy" : "/plap";

    /// <summary>The stop commands of those running: "/plap" for Plappy4ALL, "/plappy" for the original.</summary>
    internal static List<string> RunningCommands(IEnumerable<IExposedPlugin> all) {
        var running = all.Where(p => p.IsLoaded).Select(p => p.InternalName).ToHashSet();
        var commands = new List<string>();
        if(running.Contains(Plappy4All)) commands.Add("/plap");
        if(running.Contains(Original)) commands.Add("/plappy");
        return commands;
    }
}
