using System.Collections.Generic;
using Godot;

namespace ParkourMovement;

// Volume buses for the sound options: Master, then one per kind of sound, all
// sending to Master. Levels are percentages, kept in user://audio.cfg.
// 100% is the mix as it was; Master starts at 75% because it was too loud.
public static class AudioBuses
{
    public const string Master = "Master", Movement = "Movement", Fight = "Fight", Music = "Music", Menu = "Menu", Ambience = "Ambience";
    public static readonly string[] All = [Master, Movement, Fight, Music, Menu, Ambience];

    // Tests point this at a scratch file; the game uses the default.
    public static string SettingsPath = "user://audio.cfg";

    private static readonly Dictionary<string, float> Levels = new();
    private static bool _loaded;

    public static float DefaultFor(string bus) => bus == Master ? 75f : 100f;

    public static void Ensure()
    {
        foreach (var bus in All)
        {
            if (AudioServer.GetBusIndex(bus) >= 0) continue;
            int at = AudioServer.BusCount;
            AudioServer.AddBus(at);
            AudioServer.SetBusName(at, bus);
            AudioServer.SetBusSend(at, Master);
        }
        if (_loaded) return;
        _loaded = true;
        Load();
    }

    public static float Percent(string bus)
    {
        Ensure();
        return Levels.GetValueOrDefault(bus, DefaultFor(bus));
    }

    public static void SetPercent(string bus, float percent)
    {
        Ensure();
        Levels[bus] = Mathf.Clamp(percent, 0f, 100f);
        Apply(bus);
        Save();
    }

    // Re-read the saved levels (after a test writes the file, or a reset).
    public static void Reload()
    {
        _loaded = false;
        Ensure();
    }

    private static void Apply(string bus)
    {
        int at = AudioServer.GetBusIndex(bus);
        float percent = Levels.GetValueOrDefault(bus, DefaultFor(bus));
        AudioServer.SetBusMute(at, percent <= 0f);
        if (percent > 0f) AudioServer.SetBusVolumeDb(at, Mathf.LinearToDb(percent / 100f));
    }

    private static void Load()
    {
        var file = new ConfigFile();
        bool saved = file.Load(SettingsPath) == Error.Ok;
        foreach (var bus in All)
        {
            Levels[bus] = saved ? Mathf.Clamp((float)(double)file.GetValue("volume", bus, (double)DefaultFor(bus)), 0f, 100f) : DefaultFor(bus);
            Apply(bus);
        }
    }

    private static void Save()
    {
        var file = new ConfigFile();
        foreach (var bus in All) file.SetValue("volume", bus, (double)Levels.GetValueOrDefault(bus, DefaultFor(bus)));
        file.Save(SettingsPath);
    }
}
