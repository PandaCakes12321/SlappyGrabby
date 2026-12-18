using System;
using System.Text.RegularExpressions;

namespace GrabbySlappy;

// (fork) The fork owner's own copy - unlocked by the owner key, /slappy owner <word> - checks the original plugin's repo
// every few hours for a newer build and says so in chat once per build. Everyone else's copy never asks anything.
public sealed partial class Plugin {
    private const string OwnerHash = "e1d810e8f7cfe928fbdcb8b2e26c01a306e6c95b3bfc34fa9102c5041d9b0fa6";
    private const string UpstreamCsproj = "https://raw.githubusercontent.com/CandyAppleUwU/SlappyGrabby/main/source/GrabbySlappy.csproj";
    private static readonly System.Net.Http.HttpClient upstreamHttp = new() { Timeout = TimeSpan.FromSeconds(10) };
    private DateTime upstreamAskedAt = DateTime.MinValue;
    private volatile bool upstreamAsking;
    private volatile string? upstreamNews;
    private volatile int upstreamSeenNew;
    private bool? isOwner;
    private string isOwnerFor = string.Empty;

    private static string OwnerHashOf(string key) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes("SlappyGrabby-fork|owner:" + key.Trim().ToUpperInvariant()))).ToLowerInvariant();

    internal bool IsForkOwner() {
        var key = config.OwnerKey ?? string.Empty;
        if(isOwner is { } known && isOwnerFor == key) return known;
        isOwnerFor = key;
        isOwner = key.Length > 0 && OwnerHashOf(key) == OwnerHash;
        return isOwner.Value;
    }

    /// <summary>/slappy owner [word]: sets the owner key (empty: clears it); /slappy owner check: asks right away.</summary>
    internal void OwnerCommand(string word) {
        if(word.Equals("check", StringComparison.OrdinalIgnoreCase)) {
            if(!IsForkOwner()) { Chat.Print("[Slappy & Grabby] no owner key set."); return; }
            config.UpstreamSeen = 0;
            upstreamAskedAt = DateTime.MinValue;
            AskUpstream(true);
            return;
        }
        config.OwnerKey = word.Trim();
        Save();
        Chat.Print(IsForkOwner() ? "[Slappy & Grabby] owner key accepted - you'll hear when the original puts out a new build."
            : word.Trim().Length == 0 ? "[Slappy & Grabby] owner key cleared." : "[Slappy & Grabby] that's not the owner key.");
        if(IsForkOwner()) AskUpstream(false);
    }

    /// <summary>Every frame: for the owner only, asks every 3 hours once logged in; news printed from here (the game's thread).</summary>
    private void UpstreamWatchTick() {
        if(upstreamNews is { } news) { upstreamNews = null; Chat.Print(news); }
        if(upstreamSeenNew > config.UpstreamSeen) { config.UpstreamSeen = upstreamSeenNew; Save(); }
        if(upstreamAsking || !Client.IsLoggedIn || (DateTime.UtcNow - upstreamAskedAt).TotalHours < 3 || !IsForkOwner()) return;
        AskUpstream(false);
    }

    private void AskUpstream(bool sayNothingNew) {
        if(upstreamAsking) return;
        upstreamAskedAt = DateTime.UtcNow;
        upstreamAsking = true;
        var mine = typeof(Plugin).Assembly.GetName().Version?.Build ?? 0;
        var seen = config.UpstreamSeen;
        System.Threading.Tasks.Task.Run(async () => {
            try {
                var text = await upstreamHttp.GetStringAsync(UpstreamCsproj);
                var m = Regex.Match(text, @"<Version>\s*(\d+)\.(\d+)\.(\d+)");
                if(!m.Success) return;
                var theirs = int.Parse(m.Groups[3].Value);
                var version = $"{m.Groups[1].Value}.{m.Groups[2].Value}.{theirs}";
                if(theirs > mine && theirs > seen) {
                    upstreamSeenNew = theirs;   // (saved from the game's thread)
                    upstreamNews = $"[Slappy & Grabby] the original put out {version} (your fork is on {mine}) - time to merge it in.";
                } else if(sayNothingNew) upstreamNews = $"[Slappy & Grabby] the original is on {version}, your fork on {mine} - nothing new.";
            } catch(Exception ex) {
                if(sayNothingNew) upstreamNews = $"[Slappy & Grabby] couldn't reach the original's repo ({ex.Message}).";
            } finally {
                upstreamAsking = false;
            }
        });
    }
}
