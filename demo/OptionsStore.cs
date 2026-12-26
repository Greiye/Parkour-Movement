using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

// Keeps the pause menu's options and the button bindings between runs, in user://options.cfg.
// Sections: meta (schema), options (one key per row), bindings (one key per action), audio (the
// volume sliders' section, preserved untouched here). Every write loads the file first and saves
// it whole, so sections written by other parts survive. A missing file means defaults; a corrupt
// file or a schema this build doesn't know means defaults and a rewrite.
public static class OptionsStore
{
    public static string File = "user://options.cfg";
    public const int Schema = 1;

    private sealed record Entry(string Key, Func<Variant> Get, Action<Variant> Set, Variant Default);
    private static readonly List<Entry> _entries = new();

    public static string[] Keys => [.. _entries.Select(e => e.Key)];

    // Called once per option row as the menu is built; the value it has then is its default
    public static void Register(string key, Func<Variant> get, Action<Variant> set)
    {
        if (_entries.Any(e => e.Key == key)) { GD.PushWarning($"OptionsStore: duplicate key {key}, keeping the first"); return; }
        _entries.Add(new Entry(key, get, set, get()));
    }

    // Applies the saved options over the defaults, in registration order (class first, so the
    // class's own move-set choices land before the rows that can override them)
    public static void Apply()
    {
        var (file, state) = Load();
        if (state == State.Missing) return;                    // defaults already stand
        if (state == State.Bad) { ResetToDefaults(); Save(); return; }
        foreach (var entry in _entries)
            if (file.HasSectionKey("options", entry.Key))
            {
                var value = file.GetValue("options", entry.Key);
                if (value.VariantType == entry.Default.VariantType) entry.Set(value);
            }
    }

    public static void Save()
    {
        var (file, state) = Load();
        if (state == State.Bad) file = new ConfigFile();
        file.SetValue("meta", "schema", Schema);
        foreach (var entry in _entries) file.SetValue("options", entry.Key, entry.Get());
        file.Save(File);
    }

    // Options only; bindings have their own reset on the Buttons page
    public static void Reset()
    {
        ResetToDefaults();
        Save();
    }

    private static void ResetToDefaults()
    {
        foreach (var entry in _entries) entry.Set(entry.Default);
    }

    public static void SaveBindings()
    {
        var (file, state) = Load();
        if (state == State.Bad) file = new ConfigFile();
        file.SetValue("meta", "schema", Schema);
        if (file.HasSection("bindings")) foreach (string key in file.GetSectionKeys("bindings")) file.EraseSectionKey("bindings", key);
        foreach (string action in ButtonMap.Actions)
            file.SetValue("bindings", action, ButtonMap.BindingCodes(action));
        file.Save(File);
    }

    // Forces every action back to its default buttons first, then lays the saved ones over them,
    // so a binding removed from the file (or a missing file) means the usual buttons
    public static void ApplyBindings()
    {
        var (file, state) = Load();
        var saved = new Dictionary<string, InputEvent[]>();
        if (state == State.Ok && file.HasSection("bindings"))
            foreach (string action in file.GetSectionKeys("bindings"))
                saved[action] = [.. file.GetValue("bindings", action).AsStringArray()
                    .Select(ButtonMap.FromCode).Where(e => e != null)];
        ButtonMap.Restore(saved);
    }

    private enum State { Missing, Ok, Bad }

    private static (ConfigFile, State) Load()
    {
        var file = new ConfigFile();
        var error = file.Load(File);
        if (error == Error.FileNotFound) return (file, State.Missing);
        if (error != Error.Ok) return (file, State.Bad);
        return (file, (int)file.GetValue("meta", "schema", -1) == Schema ? State.Ok : State.Bad);
    }
}
