using System;
using System.Collections.Generic;

namespace Whisperglass;

internal static class ArchiveSpeakers
{
    internal static List<string> Match(IEnumerable<string> directory, Configuration config, string text)
    {
        string query = text.Trim();
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var matches = new List<string>();
        foreach (var name in directory)
        {
            var current = config.Current(name);
            if ((query.Length == 0 || name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                 current.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                 config.Display(current).Contains(query, StringComparison.OrdinalIgnoreCase)) && found.Add(current))
                matches.Add(current);
        }
        return matches;
    }

    internal static string? ResolveHistory(List<string> matches, string query)
    {
        string term = query.Trim();
        if (term.Length == 0) return null;
        if (matches.Count == 1) return matches[0];
        return matches.Find(name => string.Equals(name,term,StringComparison.OrdinalIgnoreCase));
    }

    internal static bool Includes(Configuration config, ICollection<string> names, string name)
    {
        foreach (var member in names)
            if (string.Equals(config.Current(member), config.Current(name), StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    internal static bool Add(Configuration config, Configuration.WindowConfiguration? pin,
        ICollection<string> names, string name, string self)
    {
        if (string.IsNullOrWhiteSpace(name) || Includes(config, names, name)) return false;
        name = config.Current(name);
        if (pin == null && name == config.Current(self))
        {
            config.IncludeSelf = true;
            return true;
        }
        return (pin ?? config.MainGroup).PlayerNames.Add(name);
    }
}

internal sealed class ParticipantActions
{
    private string? dismissed;
    private string[] removed = System.Array.Empty<string>();
    internal string? Removed => removed.Length == 0 ? null : removed[0];
    internal string? Dismissed => dismissed;

    internal string? Follow(string? target)
    {
        if (dismissed != target) dismissed = null;
        return dismissed == null ? target : null;
    }

    internal void Clear() { removed = Array.Empty<string>(); dismissed = null; }
    internal void Dismiss(string? target) => dismissed = target;

    internal bool Remove(Configuration config, Configuration.WindowConfiguration pin, string name)
    {
        var speaker = config.Current(name);
        var matches = new System.Collections.Generic.List<string>();
        foreach (string member in pin.PlayerNames)
            if (config.Current(member) == speaker) matches.Add(member);
        if (matches.Count == 0) return false;
        removed = matches.ToArray();
        foreach (string member in removed) pin.PlayerNames.Remove(member);
        if (pin.PlayerNames.Count == 0)
        {
            pin.Unread = 0;
            pin.PulseUntil = 0;
        }
        return true;
    }

    internal bool Restore(Configuration.WindowConfiguration pin)
    {
        bool changed = false;
        foreach (string member in removed) changed |= pin.PlayerNames.Add(member);
        removed = System.Array.Empty<string>();
        return changed;
    }
}

internal class PluginState
{
    public bool MainOpen = true;
    private bool visible;
    public bool Visible
    {
        get { return this.visible; }
        set { visible = value; if (value) MainOpen = true; }
    }
}
