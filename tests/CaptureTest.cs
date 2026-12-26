using System;
using System.IO;
using System.Text;
using Godot;
using CaptureTool;
using CaptureNode = CaptureTool.CaptureTool;

// Headless test for addons/capture_tool: node defaults, input actions, HUD
// hide/restore, output folder, headless no-capture safety, AviWriter bytes.
// Run: godot --headless --fixed-fps 60 --path . res://tests/capture_test.tscn
// Still manual (needs a display): actual photo/clip pixels, ffmpeg mp4
// conversion, Saved event on a real save, button look.
public partial class CaptureTest : Node
{
    private int _bad;
    private void Check(bool ok, string what) { if (!ok) _bad++; GD.Print((ok ? "ok    " : "FAIL  ") + what); }

    public override void _Ready()
    {
        try { Defaults(); HudToggle(); Output(); HeadlessSafety(); Avi(); }
        catch (Exception e) { _bad++; GD.Print("FAIL  " + e); }
        GD.Print(_bad == 0 ? "ALL PASSED" : _bad + " FAILED");
        GetTree().Quit(_bad == 0 ? 0 : 1);
    }

    private CaptureNode Make()
    {
        var tool = new CaptureNode();
        AddChild(tool); // _Ready binds actions and builds buttons
        return tool;
    }

    private void Defaults()
    {
        var tool = Make();
        Check(tool.PhotoKey == Key.P && tool.RecordKey == Key.V && tool.HideKey == Key.H, "default keys P/V/H");
        Check(tool.Fps == 30 && tool.MaxWidth == 1280 && tool.MaxSeconds == 120f && tool.ConvertToMp4, "clip defaults 30fps/1280/120s/mp4");
        Check(tool.Prefix == "capture" && tool.Folder == "" && !tool.IsRecording && tool.Layer == 100, "prefix/folder/idle/layer defaults");
        Check(InputMap.HasAction(CaptureNode.PhotoAction) && InputMap.HasAction(CaptureNode.RecordAction)
            && InputMap.HasAction(CaptureNode.HideAction), "photo/record/hide actions bound in _Ready");
        bool buttons = false;
        foreach (var n in tool.FindChildren("*", "Button", true, false)) buttons = true;
        Check(buttons, "capture buttons built");
        tool.QueueFree();
    }

    private void HudToggle()
    {
        var hud = new CanvasLayer();
        AddChild(hud);
        var tool = Make();
        tool.Hud = hud;
        var hide = new InputEventAction { Action = CaptureNode.HideAction, Pressed = true };
        tool._UnhandledInput(hide);
        Check(!tool.Visible && !hud.Visible, "hide action hides tool + HUD");
        tool._UnhandledInput(hide);
        Check(tool.Visible && hud.Visible, "hide action again restores tool + HUD");
        tool.QueueFree();
        hud.QueueFree();
    }

    private void Output()
    {
        var tool = Make();
        tool.Folder = "user://capture-test-out";
        string folder = tool.OutputFolder();
        Check(Directory.Exists(folder) && folder.EndsWith("capture-test-out"), $"output folder created: {folder}");
        Check(tool.OutputFolder() == folder, "output folder stable across calls");
        tool.QueueFree();
    }

    private void HeadlessSafety()
    {
        // Headless has no display: photo/record must refuse cleanly, not crash
        // or wedge IsRecording on.
        var tool = Make();
        bool saved = false;
        tool.Saved += _ => saved = true;
        tool.TakePhoto();
        tool.StartRecording();
        Check(!tool.IsRecording, "headless record refused, not recording");
        tool.ToggleRecording();
        tool.StopRecording(); // no-op when idle
        Check(!tool.IsRecording && !saved, "toggle/stop idle no-ops, no Saved event");
        tool.QueueFree();
    }

    private void Avi()
    {
        string path = ProjectSettings.GlobalizePath("user://capture-test.avi");
        byte[] even = { 0xFF, 0xD8, 1, 2, 0xFF, 0xD9 };
        byte[] odd = { 0xFF, 0xD8, 1, 0xFF, 0xD9 };
        long bytesAfterHeader;
        using (var avi = new AviWriter(path, 640, 360, 30))
        {
            bytesAfterHeader = avi.Bytes;
            avi.AddFrame(even);
            avi.AddFrame(odd); // odd length gets a pad byte
            avi.AddFrame(even);
            Check(avi.Frames == 3, "writer counts 3 frames");
            Check(avi.Bytes == bytesAfterHeader + 3 * 8 + 6 + 6 + 6, $"frame chunks 8-byte tag+size each, odd padded ({avi.Bytes - bytesAfterHeader} bytes)");
        }
        byte[] data = File.ReadAllBytes(path);
        string text = Encoding.ASCII.GetString(data);
        Check(text.StartsWith("RIFF") && text.Substring(8, 4) == "AVI ", "RIFF/AVI header");
        Check(BitConverter.ToUInt32(data, 4) == data.Length - 8, "RIFF size patched to file length - 8");
        Check(text.Contains("MJPG") && text.Contains("movi") && text.Contains("idx1"), "MJPG/movi/idx1 chunks present");
        Check(BitConverter.ToUInt32(data, 48) == 3, "avih total frames patched to 3");
        int chunks = 0;
        for (int i = 0; i + 4 <= data.Length; i++)
            if (text.Substring(i, 4) == "00dc") chunks++;
        Check(chunks == 6, $"3 frame chunks + 3 index entries ({chunks} 00dc tags)");
        File.Delete(path);
    }
}
