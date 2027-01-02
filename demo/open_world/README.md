# Open World Test

Start menu, Works In Progress. 256 x 256 m in 16 cells and a castle hill of 128 x 128 m in 4 more to the north (`cell_0_-1` and on), nothing generated: every tree is in a scene. Not part of the campaign.

| Where | File |
| --- | --- |
| The cells | `cells/cell_<x>_<z>.tscn`, 64 m each, x east, z south. Edit them in Godot |
| The ground | `ground/`: a mesh and a collision shape for each cell, the country round about, the far woods, and `heights.res`, which `Land.cs` reads. Made once, see below |
| Their stand-ins | `far/`, made from the cells: `godot --headless --path . -s tools/open_world/far_meshes.gd` after changing one |
| What is drawn for their small things | `joined/`, made from the cells: `godot --headless --path . -s tools/open_world/join_cells.gd` after changing one, or `world_stream_test` fails |
| Their shadows | `shadows/`, one mesh for each quarter of a cell, made from the cells: `godot --headless --path . -s tools/open_world/shadow_meshes.gd` after changing one |
| People's paths and spots | `town.tscn`: `TownWay` corners with the names they lead to, `TownSpot` places with what is done there and in which segments |
| The dusk woods | cell 0,0 and `forest/`, with `Forest.cs` for its sky, beams and lookouts |
| Beyond the edge | `surround.tscn` |
| What brings it together | `OpenWorld.cs`: rides (the steam wagon's coal, water, workbench and post are `WagonYard.cs`; the jeep, the dealer and how a vehicle is driven out to the player are `VehicleWorkshop.cs`), light by segment, water, journal |

`OpenWorld.Now.Segment` is the part of the day the story has reached: Morning, Market, Dusk or Night. Nothing counts time. The bell in the market sets it here until the story does, and sleeping in a tent makes it Morning (`WakeTo`). Each segment that passes fades the weapons not used in it (`WeaponFamiliarity.PassSegment`).

The woods (cell 0,0) are made by `tools/forest`: `build_forest.py` and, with a screen and not headless, `pack_forest.gd`, which writes the meshes and, given `cell`, the scene again (edits made by
hand in the scene are lost). Every tree is one node with three levels (about 900, 250 and 55 triangles); its shadow comes from the middle one, drawn in groups. Bushes, ferns and flowers are MultiMeshes too. Leaves and grass are cards of 32 and 16 pixels. Check budgets with `--rendering-method mobile`. The grass is one 16 m MultiMesh used 16 times and cleared by `ground.png`. Three
lookout trees (group `climb_tree`) have knobs to climb by, and limb climbing is on beside them.

The motorcycle stands by the road at the start, on the left. Roads and squares hold it better than grass: `OpenWorld.GripAt`.

Things that stay as they were left are nodes with `ICellState`: `KeptDoor`, `KeptItem`, `KeptFoe`. They last until the area is closed; `CellStreamer.Export` is there for the save file the game doesn't have yet. Journal pages are saved on disk.

Camping (`demo/camping/`): two tents lie on the bench by the road at the start and go into the pack, where F or Y pitches one. The pavilion is
unloaded from the steam wagon. `Camp` says where a tent fits (outside the `TownArea`, flat, dry, clear, no fight within 40 m), keeps one standing,
and lets the player sleep in it once it has a bed. It is saved in the options file, section `camp`. Sizes are in `TentKind`, looks and walls in `TentModel`
(a worn A-frame, a striped one with a ridge, a white bell), the cloth in `demo/camping/canvas/`. It is never see-through: the cutaway in its shader takes the roof and the near
wall away while the player is inside or looks at the tent from within 5 m. That is the live card "Tent cutaway" on the Systems screen, and its distance is a setting there.
`CampWork` is the cutscene of the player pitching it, packing it or laying the bed: a list of steps, each a function of 0 to 1, run backward for packing. A button, or a fight
coming near, skips to the end.
Furnishing: `DecorKind` is the list of props, `TentDecor` what stands in the tent and where more fits (0.25 m grid, a way from the door to the bed), `DecorScreen` the view from above.
A night beside props with a stat puts their worth in `CharacterStats.Rested` until the next morning. It counts only out here, and is saved with the camp.
Around the tent: `CampYard`, a `TentDecor` of free places up to 8 m away (3, 8 or 15 props), for looks only. `CampProps` makes the fire, lanterns, banners and flags in code, and
`CampSeat` is sitting on a log. What doesn't fit where the tent is pitched next is kept for the place after.
Test: `tests/camping_test.tscn`. Pictures: `tests/camp_shots.tscn`.

The coffee shop ("The Long Way Up") is the corner house west of the market: `CoffeeShop.cs` has its keeper, ordering (counter and the hatch on the lane), chairs, door and lights, `dialogue/open_world/coffeekeeper.dialogue`
what is said. A cup drunk in a chair for 3 s is Endurance +1 (`CharacterStats.Rested`) until the next segment; more cups add nothing. Open Morning to Dusk. Guests are `TownLife`'s own, at the `Coffee_*` spots in `town.tscn`;
a chair, its spot there and `seats()` in `houses.gd` belong together. Test: `tests/coffee_shop_test.tscn`.

Houses for phones, `demo/town/`: a house is one mesh with one material (`town.tres`), so one draw call, and the whole town shares one texture array of ten 64 px sheets, drawn by `tools/town/pixel_sheets.py`. No see-through glass, no cut-out leaves, no normal maps; every mesh has
its LODs. To change one: `tools/town/houses.gd` (the kit to download is named there), then `tools/open_world/far_meshes.gd`. Budget: 8,000 triangles for a closed house, 17,000 for one with rooms.

`TownLife`: 24 people at most within 50 m, let go past 60 m, swapped only out of sight. They step 1.3 m aside, foresee 1.3 s, run from a fight within 15 m and come back 5 s after it.

Draw calls. Each cell's small fixed things, trees and fences included, are drawn as two meshes in one material (`cells.tres`): the ground, which casts no shadow, and the rest, which does. `OpenWorld.Join` puts them in and
hides what they stand for; bodies and scripts stay where they are. Left out: anything with a script, see-through, or over 600 triangles. A new texture goes into `tools/open_world/sheets.py`; planks, dirt and rock are drawn by `pixel_pictures.py` beside it.
Townsfolk are one mesh each (`demo/town/townsfolk.res`, made by `tools/town/people.gd`) with a dark spot underfoot (`BlobShadows`, one draw for all of them) instead of the sun's shadow. Add a `BlobShadows` to a scene that has `Townsfolk`.
Count them with `--rendering-method mobile` too: phones use it, and it doesn't draw repeated meshes together by itself.

No fighting in town. In a peaceful `TownArea` weapons are put away at the edge and can't be drawn, no blow lands on or from anyone inside (so no organ hits), enemies let go, and nobody goes limp except a player who is knocked out.
Falls, fire and water still hurt. Outside it all comes back.

## The ground

From the river at 0 m to the town at 1.2 m, the farms at 15 m, the cliff at 26 m and the castle at 40 m. Roads stay under 13 degrees: every vehicle gets up them both ways (`hill_town_test`), with little to spare for the steam wagon.
In code `World.At(x, y, z)` is a place y metres above the ground there, `Land.Height(x, z)` the ground itself and `Land.Paved(x, z)` whether a road lies there. Things moved by hand in a cell stay where they are put.

To change the land, its roads or its level places, edit the lists at the top of `tools/open_world/heights.py`, then run these in order. Each thing in the cells goes up or down by as much as its ground:

```bash
python3 tools/open_world/heights.py /tmp/heights.bin          # numpy, scipy
xvfb-run -a godot --path . --rendering-method mobile -s tools/open_world/ground.gd -- /tmp/heights.bin
for t in far_meshes join_cells shadow_meshes; do godot --headless --path . -s tools/open_world/$t.gd; done
```

`castle.gd` lays the castle hill's four cells out afresh, ledges and trees included; run it between the two, with `flat=castle` after `ground.gd`'s file, and only for that. `MOVED` in `ground.gd` is what had to make way for a road.
The fog closes at 900 m, or at the graphics page's view distance where that is shorter.
