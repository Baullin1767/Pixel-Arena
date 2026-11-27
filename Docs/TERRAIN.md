# Photo terrain

The arena uses `Assets/PixelArena/Img/photo_2026-11-03_17-09-29.jpg`.
This is a terrain illustration rather than a regular sprite atlas, so the editor
extracts clean grass, stone and blue stone patches and mirrors their edges to
make repeatable textures. Source crop coordinates are in `ArenaTilesetBuild.cs`.

Generated assets live in `Assets/PixelArena/Art/Terrain`:

- `Grass.png`, `Stone.png`, `BlueStone.png`: repeatable texture patches.
- `Tiles/Road_00..15` and `Tiles/Blue_00..15`: 128 px sprites and native Unity
  Tile assets for all sixteen combinations of terrain at the four corners.
- `RoadAtlas.png`, `BlueAtlas.png`: atlases with two pixels of padding per tile.
- `Meshes`: persistent box meshes with UV density based on world dimensions,
  plus the combined 24 x 24 ground grid (2 m cells).

Corner bits run counterclockwise: bottom-left = 1, bottom-right = 2,
top-right = 4, top-left = 8. Adjacent tiles match when their shared corner bits
match. This supports edges, rounded bends, intersections and enclosed patches.
The tiles can be used in a Unity Tilemap; the FPS arena uses a horizontal mesh
so the existing 3D movement and collision setup remains applicable.

Use **Pixel Arena > Apply Photo Tileset To Arena** to regenerate the artwork and
apply it to the existing saved Arena scene. Save any pending Arena edits first.
The command retains geometry, colliders, spawns, bunker references and gameplay.
**Rebuild MVP Scenes and Prefabs** also reapplies the terrain after rebuilding.
The interactive alarm button retains its orange material.

The application command writes an overview to `Captures/tileset-arena.png`.
