# Third-party code

Animations are credited in `demo/models/CREDITS.md`, sounds in `addons/parkour_movement/sounds/CREDITS.md`, `addons/parkour_weapons/sounds/CREDITS.md` and `demo/sounds/CREDITS.md`, music in `addons/parkour_classes/music/CREDITS.md`.

## Godot Active Ragdoll

`addons/parkour_movement/Reel.cs` (stumbles and flinches) follows `LeanModifier` in Godot Active Ragdoll, rewritten in C# and extended.

```
MIT License

Copyright (c) 2026 Danil Khmyrov

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Destronoi
`addons/parkour_classes/props/Fracture.cs` (props splitting where they are hit) follows the cutting in Destronoi, rewritten in C#: it cuts a closed mesh with one plane after another.

```
MIT License

Copyright (c) 2024 George Power

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## KayKit
The dungeon furniture in `addons/building_module/props` comes from KayKit Dungeon Remastered 1.0, and `props/furniture/smallCabinet.glb` from KayKit Furniture Bits, both by Kay Lousberg, CC0 1.0. The other models in that folder are from Greiye/Artheria-Architect, whose `assets/props/CREDITS.md` names their makers.
The furniture and the box in `addons/parkour_classes/props/models/` come from KayKit Prototype Bits and Furniture Bits by Kay Lousberg (www.kaylousberg.com), CC0 1.0. The bottle, the crate and the barrel are made in code.

## Dialogue Manager

`addons/dialogue_manager/` is Dialogue Manager v4.3.0 by Nathan Hoad, vendored unedited (pinned; upgrades are a deliberate PR). Our wrapper is `addons/parkour_dialogue/`.

```
MIT License

Copyright (c) 2022-present Nathan Hoad and Dialogue Manager contributors.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## react-native-body-highlighter

`addons/parkour_classes/BodyArt.cs` (the injury overlay's body) is the front view of the male figure in react-native-body-highlighter 3.2.0, its muscles put together by body part.

```
MIT License

Copyright (c) 2022 ELABBASSI Hicham

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Marmor

The weapons and the armor in `addons/parkour_weapons/models` and the motorcycle in `addons/steam_motorcycle/models` and the training yard's props in `demo/training/models` (`*.glb`) were generated with [Marmor](https://github.com/AndreaDev3D/Marmor) (GPL-3.0) from our own `.marmor` files beside them, by `tools/gen_weapon_models.mjs`. Only the output is in the game; none of Marmor's code is.

The steam wagon (`addons/steam_wagon/models/steam-wagon.glb`) was made the same way from `steam-wagon.marmor`, by `tools/gen_vehicle_models.mjs`, and so was the steam jeep (`addons/steam_jeep/models/jeep.glb`) from `jeep.marmor`.

## Manhattan

`addons/parkour_movement/climbing/ParkourMotor.Rope.cs` follows the "Kestrel" swing of [Manhattan](https://patch.gg/play/blendi/manhattan) 1.1.0 (`swing/physics.js`, `swing/aim.js`): the anchor search, the line that takes itself in over the ground, the speed gained on the way down and the kick on letting go. Rewritten in C# and scaled down to this body.

```
MIT License

Copyright (c) 2026 Blendi

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and
associated documentation files (the "Software"), to deal in the Software without restriction, including
without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the
following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial
portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT
LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO
EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER
IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE
USE OR OTHER DEALINGS IN THE SOFTWARE.
```

## swingverse

The graded release (early throws forward, late throws up), the corner swing, the pull with its timed launch and the camera on the line (`ParkourMotor.Rope.cs`, `ParkourCamera.cs`) follow `strand.js`, `tether.js`, `zip.js` and `camera.js` in [swingverse](https://github.com/earthtojake/swingverse). Rewritten in C#; none of its models or its jelly code is used.

```
MIT License

Copyright (c) 2026 Thompson Labs LLC

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Cellblock

The cell streamer (`addons/world_stream`) follows the design of [Cellblock](https://github.com/liamhendricks/cellblock): hand-authored cells by grid position, threaded loading, a time budget per frame, state kept per cell. Rewritten in C#.

```
MIT License

Copyright (c) 2025 Liam J Hendricks

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Open World Test: models

- Buildings, trees, rocks and props in `demo/open_world/meshes`: [KayKit Medieval Hexagon Pack 1.0](https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0) by Kay Lousberg, CC0 1.0. Scaled, each made into one mesh.
- `demo/underwater/models/shark.glb`: the shark of [Mesh2Motion](https://github.com/Mesh2Motion/mesh2motion-app), CC0 1.0, cut down to 968 triangles. `mermaid.glb`: see `demo/underwater/CREDITS.md`.
- `addons/swimming`: `underwater.gdshader` after [godot-water](https://github.com/jalexiscv/godot-water) (MIT, © 2021 Jose Alexis Correa Valencia), `caustics.gdshader` after [godot-realtimecaustics](https://github.com/paddy-exe/godot-realtimecaustics) (MIT, paddy-exe); both licences are in `addons/swimming/LICENSE.txt`. Sounds from [40 CC0 water / splash / slime SFX](https://opengameart.org/content/40-cc0-water-splash-slime-sfx) by rubberduck, CC0 1.0.
- `demo/open_world/models/horse.glb`: the horse of [Mesh2Motion](https://github.com/Mesh2Motion/mesh2motion-app) with its idle, walk, trot, run and eating clips in one file, CC0 1.0.
- The houses in `demo/town`: walls, roofs, windows, doors, and stairs from [Medieval Village MegaKit](https://quaternius.com/packs/medievalvillagemegakit.html) (Standard) by Quaternius, CC0 1.0, cut down and made into one mesh a house by `tools/town/houses.gd`. Bread, cheese, sacks, barrel, hearth, rug, books and the lamp are our own, from Artheria-Architect. The rest was made for this project.
- The woods in `demo/open_world/forest`: [Stylized Nature MegaKit](https://opengameart.org/content/stylized-nature-megakit) (free version) by Quaternius, CC0 1.0. `tools/forest` redraws its textures at 64 to 192 pixels, rebuilds the trunks and crowns at under 1,000 triangles a tree and adds two coarser levels. The grass, the sky, the light beams and the sway are our own.
- The hills in `demo/open_world/ground`: the erosion in `tools/open_world/heights.py` is adapted from [terrain-erosion-3-ways](https://github.com/dandrino/terrain-erosion-3-ways), MIT, © 2018 Daniel Andrino. The castle and the ground's textures are our own.
- The textures in `demo/open_world/textures` were made for this project.

## Kyokushin karate motion capture (Taekwondo's front, round and spinning hook kicks)

`addons/parkour_classes/taekwondo/KickCapture.Data.cs` and the clip `spin_hook_kick` in `demo/models/soldier.glb` and `kori.glb` are made by `tools/kick_capture.py` from [Multimodal dataset of one Kyokushin karate athlete (B0367)](https://doi.org/10.6084/m9.figshare.12925757), CC0 1.0, described in A. Szczęsna, M. Błaszczyszyn and M. Pawlyta, [Optical motion capture dataset of selected techniques in beginner and advanced Kyokushin karate athletes](https://doi.org/10.1038/s41597-021-00801-5) (Scientific Data, 2021).

## Recorded voices

The clips in `demo/voices` were made for this project with [Kokoro-82M](https://huggingface.co/hexgrad/Kokoro-82M) (Apache 2.0) by `tools/record_voices.py`. The clips of the game's own languages (`tongues` in `demo/voices/cast.json`) were made with [Supertonic 3](https://github.com/supertone-inc/supertonic) (model: OpenRAIL-M). All these voices are machine-generated, except the Orcish words, which are the project owner's own recording. The models, [kokoro-onnx](https://github.com/thewh1teagle/kokoro-onnx) and [misaki](https://github.com/hexgrad/misaki) are not in the game.

## Catfolk head

`demo/models/cat-head.glb` is the head of [Tiger character OBJ](https://opengameart.org/content/tiger-character-obj) (CC0), cut off, reduced from 240,000 to about 3,000 faces, narrowed at the neck, painted, and given eyes and a dark inside of the mouth.
