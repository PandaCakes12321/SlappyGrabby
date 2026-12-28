using System;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace GrabbySlappy;

// (fork) The fork owner's own copy - unlocked by the owner key, /slappy owner <word> - checks the original plugin's repo
// every few hours for a newer build and says so in chat once per build. Everyone else's copy never asks anything.
internal sealed class OwnerWatch(Settings config, Action save, Action<string> say, Func<bool> loggedIn, Func<int> ourBuild) {
    private const string OwnerHash = "e1d810e8f7cfe928fbdcb8b2e26c01a306e6c95b3bfc34fa9102c5041d9b0fa6";
    private const string UpstreamCsproj = "https://raw.githubusercontent.com/CandyAppleUwU/SlappyGrabby/main/source/GrabbySlappy.csproj";
    private static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private DateTime askedAt = DateTime.MinValue;
    private volatile bool asking;
    private volatile string? news;
    private volatile int seenNew;
    private bool? isOwner;
    private string ownerFor = string.Empty;

    private static string OwnerHashOf(string key) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes("SlappyGrabby-fork|owner:" + key.Trim().ToUpperInvariant()))).ToLowerInvariant();

    internal bool IsOwner() {
        var key = config.OwnerKey ?? string.Empty;
        if(isOwner is { } known && ownerFor == key) return known;
        ownerFor = key;
        isOwner = key.Length > 0 && OwnerHashOf(key) == OwnerHash;
        return isOwner.Value;
    }

    /// <summary>/slappy owner [word]: sets the owner key (empty: clears it); /slappy owner check: asks right away.</summary>
    internal void Command(string word) {
        if(word.Equals("check", StringComparison.OrdinalIgnoreCase)) {
            if(!IsOwner()) { say("[Slappy & Grabby] no owner key set."); return; }
            config.UpstreamSeen = 0;
            askedAt = DateTime.MinValue;
            Ask(true);
            return;
        }
        config.OwnerKey = word.Trim();
        save();
        say(IsOwner() ? "[Slappy & Grabby] owner key accepted - you'll hear when the original puts out a new build."
            : word.Trim().Length == 0 ? "[Slappy & Grabby] owner key cleared." : "[Slappy & Grabby] that's not the owner key.");
        if(IsOwner()) Ask(false);
    }

    /// <summary>Every frame (the game's thread): for the owner only, asks every 3 hours once logged in; news printed from here.</summary>
    internal void Tick() {
        if(news is { } text) { news = null; say(text); }
        if(seenNew > config.UpstreamSeen) { config.UpstreamSeen = seenNew; save(); }
        if(asking || !loggedIn() || (DateTime.UtcNow - askedAt).TotalHours < 3 || !IsOwner()) return;
        Ask(false);
    }

    private void Ask(bool sayNothingNew) {
        if(asking) return;
        askedAt = DateTime.UtcNow;
        asking = true;
        var mine = ourBuild();
        var seen = config.UpstreamSeen;
        Task.Run(async () => {
            try {
                var text = await http.GetStringAsync(UpstreamCsproj);
                var m = Regex.Match(text, @"<Version>\s*(\d+)\.(\d+)\.(\d+)");
                if(!m.Success) return;
                var theirs = int.Parse(m.Groups[3].Value);
                var version = $"{m.Groups[1].Value}.{m.Groups[2].Value}.{theirs}";
                if(theirs > mine && theirs > seen) {
                    seenNew = theirs;   // (saved from the game's thread)
                    news = $"[Slappy & Grabby] the original put out {version} (your fork is on {mine}) - time to merge it in.";
                } else if(sayNothingNew) news = $"[Slappy & Grabby] the original is on {version}, your fork on {mine} - nothing new.";
            } catch(Exception ex) {
                if(sayNothingNew) news = $"[Slappy & Grabby] couldn't reach the original's repo ({ex.Message}).";
            } finally {
                asking = false;
            }
        });
    }
}
