# capture_tool — module contract

Photo and clip capture for playtest evidence and YouTube: stills, rolling
clips, HUD hiding, state tags in filenames. Graph rules:
[../../MODULES.md](../../MODULES.md).

## Entry points (host-facing)

- `CaptureTool` (CanvasLayer): drop it in the scene; photo/record inputs
  and output paths are configured on the node. Hosts read its state to
  hide HUD/readouts while capturing.
- `AviWriter`: the clip encoder behind it; hosts should not need it
  directly.

## Dependencies

- May reference: **no other addon.** Godot + BCL only.
- Forbidden: every other addon namespace and any `demo/` type. Capture
  must work in any host scene, so it observes through the tree/signals
  the host offers, never by reaching into game classes.

## Test

`tests/capture_test.tscn` covers headless-testable behavior: node
defaults, input-action binding, HUD hide/restore, output folder,
headless photo/record refusal, and `AviWriter` file bytes (RIFF/MJPG/
index patching). Still manual (needs a display): actual photo/clip
pixels, ffmpeg mp4 conversion, `Saved` on a real save — take a photo
and a clip in the demo and verify the files land and open.

```sh
godot --headless --fixed-fps 60 --path . res://tests/capture_test.tscn
```

## Changing this module

Keep the host surface tiny: node + signals + files on disk. New capture
modes (replay buffer, comic export) start as output-format additions
behind the same node, not new host wiring.
