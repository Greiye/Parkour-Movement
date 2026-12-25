# Animation credits

Most clips in `soldier.glb` and `kori.glb` come from [Mesh2Motion](https://github.com/Mesh2Motion/mesh2motion-app) (commit `342da14`), which releases its rigs and animations under CC0 1.0. They were retargeted to the soldier's rig with `tools/retarget.py`.

| Clip | Source (`static/assets/human/animations/`) |
|---|---|
| idle, slow_walk, walk, jog, sprint | idle-a, walk-relaxed, walk, jog, sprint |
| jump_start, jump_air, land | jump-start, jump-air, jump-land |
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

The boxing and karate clips are motion capture of real fighters from the [CMU Graphics Lab Motion Capture Database](http://mocap.cs.cmu.edu), free for use in research and commercial projects, in [Bruce Hahne's BVH conversion](https://github.com/una-dinosauria/cmu-mocap). `tools/retarget_bvh.py` baked them onto both models and lists the moment each was taken from. The data used in this project was obtained from mocap.cs.cmu.edu. The database was created with funding from NSF EIA-0196217.

| Clip | Capture |
|---|---|
| box_stance, box_jab | 15_13 (mirrored) |
| box_cross, box_hook, box_uppercut | 13_17, 14_01, 17_10 |
| karate_front_stance, karate_front_kick | 135_04 |
| karate_back_stance, karate_block | 135_10 (the block mirrored) |
| karate_lunge_punch, karate_reverse_punch | 135_06, 135_02 |
| karate_round_kick, karate_side_kick | 135_07, 135_11 |

The CC0 licence covers the Mesh2Motion animations only, not the soldier model or its textures.

`kori.glb` is KORI from [Iron Sparrow](https://github.com/Greiye/IronSparrow-DroneGame), built there by `tools/make-kori.py` on the soldier's skeleton, with the soldier's clips copied in. To change KORI, rebuild the file there, copy it here and run `tools/fit-kori-coat.py` on it, which keeps the thighs inside the coat. The player is `kori.glb` and the enemies are `soldier.glb`, which is also the rig that script reads.
The CC0 licence does not cover KORI's model or texture either.
