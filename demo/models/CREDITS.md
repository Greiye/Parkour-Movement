# Animation credits

Many of the Mesh2Motion clips are themselves from Quaternius' Universal Animation Libraries (CC0), so those packs add nothing new here.

Most clips in `soldier.glb` and `kori.glb` come from [Mesh2Motion](https://github.com/Mesh2Motion/mesh2motion-app) (commit `342da14`), which releases its rigs and animations under CC0 1.0. They were retargeted to the soldier's rig with `tools/retarget.py`.

| Clip | Source (`static/assets/human/animations/`) |
|---|---|
| idle, slow_walk, sprint | idle-a, walk-relaxed, sprint |
| jump_start, jump_air | jump-start, jump-air |
| roll | roll |
| mantle | climbup-1m-rm |
| dash | sword-dash-rm |
| strafe_left, strafe_right | strafe-left, strafe-right |
| wall_kick, wall_kick_air | ninjajump-start, ninjajump-idle |
| slide_start, slide | slide-start, slide |
| wall_run_right, wall_run_left | wall-run (mirrored for left) |
| ledge_hang, ledge_climb, ledge_jump | ledge-hang, ledge-climb-up, climb-wall |
| backflip, aerial | backflip, jumping-jacks (pose only; the turn is done in code) |
| crouch_idle, crouch_walk, crawl | crouch-idle, crouch-walk, crawl |
| beam_walk, pole_climb | tightrope-walk, climb-pipe |
| drunk_walk, fall_front, fall_back, get_up | drunk-walk, death-a, hit-knockback, laytoidle |
| walk_back, jump_hop | walk-backwards, jump-2 |
| dodge_left, dodge_right, dodge_back | dodge-left, dodge-right, dodge-back |
| prone_aim, supine | pistol-prone, sleeping |
| knife_throw, slash, stab | knife-throw, one-hand-slash-combo, dagger-stab |
| guard, punch_cross, punch_jab, overhead_slam | fighting-idle, punch-cross, punch-jab, two-handed-overhead-slam |
| push, shove | push, two-hand-blast |
| hit_chest, hit_head | hit-chest, hit-head |
| swim, swim_under, swim_idle (`kori.glb` only) | swim-fwd, swim-2, swim-idle |

The boxing, karate, walk, jog, jump and landing clips are motion capture of real people from the [CMU Graphics Lab Motion Capture Database](http://mocap.cs.cmu.edu), free for use in research and commercial projects, in [Bruce Hahne's BVH conversion](https://github.com/una-dinosauria/cmu-mocap). `tools/retarget_bvh.py` baked them onto both models and lists the moment each was taken from. The data used in this project was obtained from mocap.cs.cmu.edu. The database was created with funding from NSF EIA-0196217.

| Clip | Capture |
|---|---|
| box_stance, box_jab | 15_13 (mirrored) |
| box_cross, box_hook, box_uppercut | 13_17, 14_01, 17_10 |
| karate_front_stance, karate_front_kick | 135_04 |
| karate_back_stance, karate_block | 135_10 (the block mirrored) |
| karate_lunge_punch, karate_reverse_punch | 135_06, 135_02 |
| karate_round_kick, karate_side_kick | 135_07, 135_11 |
| ball_jump_shot, ball_layup | 124_05, 124_06 |
| walk, jog | 35_01, 127_08 |
| jump_stride_left, jump_stride_right | 127_27 (the right one mirrored) |
| jump_up, land | 13_39 |

`spin_hook_kick` is a karate athlete's, from the [Kyokushin karate captures](https://doi.org/10.6084/m9.figshare.12925757) (CC0 1.0), baked by `tools/kick_capture.py`.

The CC0 licence covers the Mesh2Motion animations only, not the soldier model or its textures.

`kori.glb` is KORI, the player; the enemies are `soldier.glb`. She is built by `tools/kori` on the skeleton both models share, which keeps every clip as it was:

- Body and finger bones: [MakeHuman / MPFB](https://github.com/makehumancommunity/mpfb2) core assets, CC0 1.0. The lab coat is grown from its suit.
- Face and hair: [VRoid Studio's HairSample_Male](https://opengameart.org/content/vroid-studio-cc0-models) by the VRoid project, CC0 1.0, with the hair recoloured silver and split over spring bones.

`kori_fitted.glb` is the same KORI in a fitted long-sleeved top and leggings, from the same sources: a mesh for the skeleton in `kori.glb`, without the clips. `demo/Outfits.cs` puts it on. Add `fitted` after the arguments of `build.py`, `low.py` and `write.py` to make it.

To change her, run `tools/kori/build.py` and then `write.py` (`pip install --no-deps bpy`, and `numpy` and `pillow`). `addons/parkour_movement/SoftParts.cs` swings the `Hair_*`, `Coat_*` and `*Chest` bones.
Until December 2026 KORI came from Iron Sparrow's `tools/make-kori.py`; that game still uses that model.

Since December 2026 the jacket and trousers of `soldier.glb` are one jointed body from [MakeHuman](https://github.com/makehumancommunity/mpfb2) (CC0), painted with the soldier's own clothes by `tools/soldier/build.py`. Its head, fists, boots, skeleton and clips are the ones it had.

`demo/chapter1/company/dog.glb`: the dog from [Mesh2Motion](https://github.com/Mesh2Motion/mesh2motion-app) (CC0 assets), with its idle, walk, trot, run, jump, bark, sit, play bow, shake and fetch clips merged into one file.

`soldier_woman.glb` is Soldier Woman, the closet's third body: a mesh for the skeleton in `kori.glb` with joints and hair, cloth and soft bones of her own. Her shape and paint come from two characters by [Vault Models](https://sketchfab.com/Vault_Models), [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/), rebuilt in parts, fitted and repainted by `assets-src/character` in the [character designer](https://github.com/Greiye/character-designer), then made into one mesh by `tools/soldier_woman/build.py`. `demo/Expressions.cs` moves her eyes, brows and mouth.
