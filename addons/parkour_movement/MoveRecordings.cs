using System.Collections.Generic;
using Godot;

namespace ParkourMovement;

// Finds the recorded takes for MoveSounds: numbered files such as land/roll_01.wav, roll_02.wav and so on. Add or remove
// takes freely. Each sound picks one at random, never the same one twice in a row.
public static class MoveRecordings
{
    // Sound, file without its number, and decibels that set it level with the others
    private static readonly (string Name, string File, float Trim)[] Takes =
    {
        ("cloth", "cloth/cloth", 4f), ("whoosh", "wind/air_whoosh", 0f),
        ("jump", "jump/jump", -2f), ("wall_jump", "jump/wall_jump", -4f),
        ("land_soft", "land/land_soft", 2f), ("land_hard", "land/land_hard", -3f), ("roll", "land/roll", 3f),
        ("grab", "traversal/ledge_grab", 0f), ("vault", "traversal/vault", 1f), ("climb", "traversal/climb_up", 0f), ("wall_step", "traversal/wall_run_step", 4f),
        ("hold", "traversal/hold", 2f), ("bar_grab", "traversal/bar_grab", 0f), ("slip", "traversal/slip", 0f),
        ("shimmy", "traversal/shimmy", 2f), ("pipe_move", "traversal/pipe_move", 2f), ("bar_creak", "traversal/bar_creak", 2f), ("let_go", "traversal/let_go", 1f),
        ("squeeze", "traversal/squeeze", 2f), ("lower", "traversal/lower", 1f), ("step_up", "traversal/step_up", 1f), ("wobble", "traversal/wobble", 2f),
        ("stumble", "traversal/stumble", 0f), ("pivot", "traversal/pivot", 0f), ("sneak", "traversal/sneak", 11f), ("push_off", "traversal/push_off", 0f),
        ("lunge", "traversal/lunge", 0f), ("get_up", "traversal/get_up", 2f), ("burst", "wind/burst", 0f),
        ("crawl", "traversal/crawl", 2f), ("prone", "traversal/prone", 1f), ("cover", "traversal/cover", 1f),
        ("effort", "voice/effort", -4f), ("grunt", "voice/grunt", -2f), ("jump_grunt", "voice/jump_grunt", -4f), ("breath", "voice/breath", 7f),
        ("gasp", "voice/gasp", 2f), ("sigh", "voice/sigh", 3f),
    };
    private static readonly (string Name, string File, float Trim)[] Loops =
    {
        ("wind_run", "wind/wind_run_loop", 0f), ("wind_fast", "wind/wind_fast_loop", 0f), ("wind_fall", "wind/wind_fall_loop", 0f),
        ("zip", "traversal/zip_loop", 0f), ("pole_slide", "traversal/pole_loop", 0f),
    };
    private static readonly (string Surface, string File)[] Grounds =
        { ("stone", "concrete"), ("grass", "grass_dirt"), ("gravel", "gravel"), ("metal", "metal"), ("wood", "wood"), ("wet", "wet") };

    public static Dictionary<string, (AudioStream Stream, float Trim)> Load(string folder)
    {
        var found = new Dictionary<string, (AudioStream, float)>();
        if (string.IsNullOrEmpty(folder)) return found;
        foreach (var (name, file, trim) in Takes) AddTakes(name, file, trim);
        foreach (var (name, file, trim) in Loops) AddLoop(name, file, trim);
        foreach (var (surface, file) in Grounds)
        {
            AddTakes("step_" + surface, $"footsteps/{file}/step_{file}", 4f);
            AddTakes("sprint_" + surface, $"footsteps/{file}/sprint_{file}", 0f);
            if (surface != "stone") AddTakes("land_" + surface, "land/land_" + surface, 0f);     // on top of land_hard
            string slide = surface switch { "grass" => "grass", _ => file };
            AddTakes("slide_start_" + surface, "slide/slide_start_" + slide, -1f);
            AddTakes("slide_end_" + surface, "slide/slide_end_" + slide, 0f);
            AddLoop("slide_loop_" + surface, "slide/slide_loop_" + slide, 0f);
        }
        return found;

        void AddTakes(string name, string file, float trim)
        {
            var takes = new AudioStreamRandomizer { RandomVolumeOffsetDb = 1f };
            for (int i = 1; ResourceLoader.Exists(Take(i)); i++) takes.AddStream(-1, GD.Load<AudioStream>(Take(i)));
            if (takes.StreamsCount > 0) found[name] = (takes, trim);
            string Take(int i) => $"{folder.TrimEnd('/')}/{file}_{i:00}.wav";
        }

        void AddLoop(string name, string file, float trim)
        {
            string path = $"{folder.TrimEnd('/')}/{file}.wav";
            if (!ResourceLoader.Exists(path) || GD.Load(path) is not AudioStreamWav loop) return;
            (loop.LoopMode, loop.LoopBegin, loop.LoopEnd) = (AudioStreamWav.LoopModeEnum.Forward, 0, (int)(loop.GetLength() * loop.MixRate));
            found[name] = (loop, trim);
        }
    }
}
