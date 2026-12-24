using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Godot;

namespace CaptureTool;

// In-game screenshots and video clips, saved locally. Add it to any scene.
//
// Clips are Motion-JPEG .avi files, or .mp4 when ffmpeg is installed. Video only, no sound.
[GlobalClass]
public partial class CaptureTool : CanvasLayer
{
    // Input actions, made from the keys and buttons below, so a game can rebind them
    public const string PhotoAction = "capture_photo", RecordAction = "capture_record", HideAction = "capture_hide";

    [Export] public Key PhotoKey { get; set; } = Key.P;
    [Export] public Key RecordKey { get; set; } = Key.V;
    [Export] public Key HideKey { get; set; } = Key.H;          // hides Hud and the buttons, for clean footage
    [Export] public JoyButton PhotoButton { get; set; } = JoyButton.DpadUp;   // Invalid turns it off
    [Export] public JoyButton RecordButton { get; set; } = JoyButton.DpadDown;
    [Export] public CanvasLayer Hud { get; set; }
    [Export] public string Prefix { get; set; } = "capture";
    [Export] public string Folder { get; set; } = "";           // empty: <Pictures>/<project name>
    [Export] public int Fps { get; set; } = 30;
    [Export] public int MaxWidth { get; set; } = 1280;          // clips only; photos are full size
    [Export] public float MaxSeconds { get; set; } = 120f;
    [Export] public bool ConvertToMp4 { get; set; } = true;

    // Describes the game state for the file name, e.g. "agility12-wall-run".
    public Func<string> Tag { get; set; }

    public event Action<string> Saved;

    public bool IsRecording { get; private set; }

    private Button _photoButton, _recordButton;
    private Label _message;
    private float _messageTime;
    private string _title;

    private BlockingCollection<(Image Image, int Index)> _queue;
    private Task _writer;
    private double _elapsed;
    private int _nextFrame;
    private int _shownSecond;

    public override void _Ready()
    {
        Layer = 100;
        ProcessMode = ProcessModeEnum.Always; // keeps working while the game is paused
        _title = ProjectSettings.GetSetting("application/config/name").AsString();

        Bind(PhotoAction, PhotoKey, PhotoButton);
        Bind(RecordAction, RecordKey, RecordButton);
        Bind(HideAction, HideKey, JoyButton.Invalid);

        var box = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Begin };
        box.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        box.GrowHorizontal = Control.GrowDirection.Begin;
        box.OffsetRight = box.OffsetLeft = -16f;
        box.OffsetTop = 16f;
        AddChild(box);

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        box.AddChild(row);
        _photoButton = AddButton(row, "", TakePhoto);
        _recordButton = AddButton(row, "", ToggleRecording);
        AddButton(row, "Open folder", () => OS.ShellOpen(OutputFolder()));
        _message = new Label { HorizontalAlignment = HorizontalAlignment.Right };
        box.AddChild(_message);
        UpdateButton();

        RenderingServer.FramePostDraw += OnFrameDrawn;
    }

    public override void _ExitTree()
    {
        RenderingServer.FramePostDraw -= OnFrameDrawn;
        if (IsRecording) StopRecording();
        _writer?.Wait(TimeSpan.FromSeconds(20)); // finish the file before quitting
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Hit(e, PhotoAction)) TakePhoto();
        else if (Hit(e, RecordAction)) ToggleRecording();
        else if (Hit(e, HideAction))
        {
            Visible = !Visible;
            if (Hud != null) Hud.Visible = Visible;
        }
    }

    // A trigger says that it is pressed again and again
    private static bool Hit(InputEvent e, string action) => e.IsActionPressed(action) && (e is not InputEventJoypadMotion || Input.IsActionJustPressedByEvent(action, e));

    // A project with its own bindings for these keeps them
    private static void Bind(string action, Key key, JoyButton button)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action, 0.5f);
        if (key != Key.None) InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key, Device = -1 });
        if (button != JoyButton.Invalid) InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = button, Device = -1 });
    }

    // As bound now
    private static string KeyOf(string action)
    {
        foreach (var e in InputMap.ActionGetEvents(action))
            if (e is InputEventKey k) return $" [{OS.GetKeycodeString(k.PhysicalKeycode)}]";
        return "";
    }

    public override void _Process(double delta)
    {
        if (_messageTime > 0f && (_messageTime -= (float)delta) <= 0f) _message.Text = "";
        if (Engine.GetProcessFrames() % 30 == 0) UpdateButton();    // the keys may have changed
        if (!IsRecording) return;
        _elapsed += delta;
        if ((int)_elapsed != _shownSecond) UpdateButton();
        if (_elapsed >= MaxSeconds) StopRecording();
    }

    public string OutputFolder()
    {
        string folder = Folder != "" ? ProjectSettings.GlobalizePath(Folder)
            : Path.Combine(OS.GetSystemDir(OS.SystemDir.Pictures) is { Length: > 0 } p ? p : OS.GetUserDataDir(), SafeName(_title));
        Directory.CreateDirectory(folder);
        return folder;
    }

    public void TakePhoto()
    {
        Image image = Grab();
        if (image == null) return;
        try
        {
            string path = NewPath("png");
            Task.Run(() =>
            {
                Error error = image.SavePng(path);
                Report(error == Error.Ok ? path : null, error.ToString());
            });
        }
        catch (Exception e) { Report(null, e.Message); }
    }

    public void ToggleRecording()
    {
        if (IsRecording) StopRecording(); else StartRecording();
    }

    public void StartRecording()
    {
        if (IsRecording) return;
        if (_writer is { IsCompleted: false }) { Show("Still saving the last clip"); return; }
        Image first = Grab();
        if (first == null) return;

        // Fixed for the whole clip, even if the window is resized. Video needs even sizes.
        float scale = Math.Min(1f, MaxWidth / (float)first.GetWidth());
        int width = Math.Max(2, (int)(first.GetWidth() * scale) / 2 * 2);
        int height = Math.Max(2, (int)(first.GetHeight() * scale) / 2 * 2);
        string path;
        try { path = NewPath("avi"); }
        catch (Exception e) { Report(null, e.Message); return; }

        var queue = _queue = new BlockingCollection<(Image, int)>(8);
        _elapsed = 0;
        _nextFrame = 0;
        IsRecording = true;
        UpdateButton();
        int fps = Fps;
        bool mp4 = ConvertToMp4;
        _writer = Task.Run(() => WriteClip(queue, path, width, height, fps, mp4));
    }

    public void StopRecording()
    {
        if (!IsRecording) return;
        IsRecording = false;
        _queue.CompleteAdding();
        UpdateButton();
        Show("Saving clip...");
    }

    private void OnFrameDrawn()
    {
        if (!IsRecording) return;
        if (_writer.IsCompleted) { StopRecording(); return; } // writing failed; already reported
        int index = (int)(_elapsed * Fps);
        if (index < _nextFrame || _queue.Count >= _queue.BoundedCapacity) return;
        Image image = GetViewport().GetTexture().GetImage();
        if (image != null && _queue.TryAdd((image, index))) _nextFrame = index + 1;
    }

    // Runs on a worker thread. Skipped frames repeat the previous one, so speed stays correct.
    private void WriteClip(BlockingCollection<(Image Image, int Index)> queue, string path, int width, int height, int fps, bool mp4)
    {
        try
        {
            using (var avi = new AviWriter(path, width, height, fps))
            {
                byte[] last = null;
                foreach (var (image, index) in queue.GetConsumingEnumerable())
                {
                    while (last != null && avi.Frames < index) avi.AddFrame(last);
                    if (image.GetWidth() != width || image.GetHeight() != height)
                        image.Resize(width, height, Image.Interpolation.Bilinear);
                    image.Convert(Image.Format.Rgb8);
                    last = image.SaveJpgToBuffer(0.9f);
                    image.Dispose();
                    avi.AddFrame(last);
                    if (avi.Bytes > 1_900_000_000) break; // AVI size limit
                }
            }
            Report(mp4 ? ToMp4(path) : path, "");
        }
        catch (Exception e) { Report(null, e.Message); }
    }

    // Uses ffmpeg if it is installed; otherwise keeps the .avi.
    private static string ToMp4(string avi)
    {
        string mp4 = Path.ChangeExtension(avi, "mp4");
        try
        {
            var info = new ProcessStartInfo("ffmpeg") { UseShellExecute = false, CreateNoWindow = true };
            foreach (var arg in new[] { "-loglevel", "quiet", "-nostdin", "-y", "-i", avi, "-c:v", "libx264", "-preset", "veryfast",
                         "-crf", "20", "-pix_fmt", "yuv420p", "-movflags", "+faststart", mp4 }) info.ArgumentList.Add(arg);
            using var process = Process.Start(info);
            process.WaitForExit();
            if (process.ExitCode == 0 && new FileInfo(mp4).Length > 0) { File.Delete(avi); return mp4; }
            File.Delete(mp4);
        }
        catch (Exception) { /* ffmpeg not installed */ }
        return avi;
    }

    private Image Grab()
    {
        Image image = DisplayServer.GetName() == "headless" ? null : GetViewport().GetTexture().GetImage();
        if (image == null) Show("Capture is not available without a display");
        return image;
    }

    private string NewPath(string extension)
    {
        string tag = Tag?.Invoke() is { Length: > 0 } t ? t + "-" : "";
        string name = SafeName($"{Prefix}-{tag}{DateTime.Now:yyyy-MM-dd-HH-mm-ss-fff}").Replace(' ', '-');
        return Path.Combine(OutputFolder(), $"{name}.{extension}");
    }

    private static string SafeName(string name)
    {
        foreach (char c in "\\/:*?\"<>|") name = name.Replace(c, '_');
        return name.Trim();
    }

    // Safe to call from any thread.
    private void Report(string path, string error) => Callable.From(() =>
    {
        if (!IsInstanceValid(this)) return;
        Show(path != null ? $"Saved {Path.GetFileName(path)}" : $"Capture failed: {error}");
        if (path == null) { GD.PushWarning($"Capture failed: {error}"); return; }
        GD.Print($"Saved {path}");
        Saved?.Invoke(path);
    }).CallDeferred();

    private void Show(string text) { _message.Text = text; _messageTime = 4f; }

    private void UpdateButton()
    {
        _shownSecond = (int)_elapsed;
        string time = $"{_shownSecond / 60}:{_shownSecond % 60:00}";
        _recordButton.Text = IsRecording ? $"■ Stop {time}{KeyOf(RecordAction)}" : $"● Record{KeyOf(RecordAction)}";
        _photoButton.Text = $"Photo{KeyOf(PhotoAction)}";
        _recordButton.Modulate = IsRecording ? new Color(1f, 0.4f, 0.4f) : Colors.White;
        // Still shows that it's recording when the buttons are hidden
        GetWindow().Title = IsRecording ? $"● REC {time} - {_title}" : _title;
    }

    private static Button AddButton(Container parent, string text, Action pressed)
    {
        // No focus, so Space and Enter stay with the game
        var button = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        button.Pressed += pressed;
        parent.AddChild(button);
        return button;
    }
}
