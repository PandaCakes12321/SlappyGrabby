using System;

namespace GrabbySlappy;

// The settings saved: as they are is taken on the game's thread, at most twice a second; making the file's text and writing it is done off it. A slider
// dragged wrote all of them, and waited for the disk, every frame.
public sealed partial class Plugin {
    private const string SettingsWrite = "settings";
    private const double SaveEvery = .5, SaveAgainAfter = 10;
    private LatestWrites? writes;
    private LatestWrites Writes => writes ??= new((name, ex) => {
        if(name == SettingsWrite) settingsFailed = true; else syncFileFailed = true;
        Log.Warning($"[save] {(name == SettingsWrite ? "the settings" : "this character's sync file")} couldn't be written, tried again: {ex.Message}");
    });
    private volatile bool saveWanted, settingsFailed, syncFileFailed;
    private bool saveDirect = true;             // (loading, and once unloaded: nothing comes by every frame to do it - written there and then)
    private double saveNotBefore;

    internal void Save() {
        AutoPrefsFollow();   // (a default changed: the auto pairs it wasn't changed for go along - ConsentRules.cs)
        ipcSettingsTouched = true;   // (IPC: whether they're other than they were, told - IpcGpose.cs)
        saveWanted = true;
        if(saveDirect) SaveSettled();
    }

    /// <summary>Saved, and on the disk before it goes on: what can't be made again (a new sync code).</summary>
    private void SaveAtOnce() { Save(); SaveSettled(); }

    /// <summary>(The game's tick) what's been asked to be saved since, begun.</summary>
    private void SaveTick() {
        var now = clock.Elapsed.TotalSeconds;
        if(now < saveNotBefore) return;
        var again = settingsFailed || syncFileFailed;
        if(!saveWanted && !again) return;
        settingsFailed = false;
        saveNotBefore = now + (again ? SaveAgainAfter : SaveEvery);
        try { SaveBegin(); }
        catch(Exception ex) { saveWanted = true; saveNotBefore = now + SaveAgainAfter; Log.Warning($"[save] the settings couldn't be saved, tried again: {ex.Message}"); }
    }

    private void SaveBegin() {
        var from = System.Diagnostics.Stopwatch.GetTimestamp();
        saveWanted = false;
        // (in GPose: your DPS settings as they were before it saved - what's changed there is GPose's only. The pairs and what they may do aren't:
        // kept now, the game may be closed from here)
        var mine = mainConfig;
        if(gposeMineBefore != null) {
            mine = CopyOfMySettings();
            GposeMineRestore(mine);
        }
        var text = Newtonsoft.Json.JsonConvert.SerializeObject(mine, ProfileJson);
        var id = Interface.WorkingPluginId;
        Writes.Put(SettingsWrite, () => Configs.Save(
            Newtonsoft.Json.JsonConvert.DeserializeObject<Settings>(text, ProfileJson) ?? throw new InvalidOperationException("nothing to save"), ConfigName, id));
        WriteSyncFile();
        savedMs += System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds;
    }

    /// <summary>What's to be saved, written before it goes on.</summary>
    private void SaveSettled() {
        if(saveWanted || settingsFailed || syncFileFailed) { settingsFailed = false; SaveBegin(); }
        if(!Writes.Settle(TimeSpan.FromSeconds(5))) Log.Warning("[save] the settings are still being written");
    }

    /// <summary>(Unloading, last) all of it on the disk; anything after that written there and then.</summary>
    private void SaveEnd() { saveDirect = true; SaveSettled(); }
}
