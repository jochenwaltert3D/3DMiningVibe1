UNDERHEW FREE SAMPLER (GLB + FBX + OBJ)
by SM1RK

18 pieces from UNDERHEW with a small cave scene, so you can try the kit and its three colourways in your engine first. The full kit has 231 pieces: cave tunnels and caverns, timbered mine tunnels and a shaft, track with switches and minecarts, crystals, ore and formations, mine works and a miners' camp, with LOD1 versions, three demo scenes, a Godot 4 demo project and a three.js example page.

WHAT IS IN THE ZIP
models/glb/             18 GLB files (binary glTF 2.0), texture inside
models/glb-lod1/        1 lighter LOD1 GLB file
models/glb-collision/   13 GLB files: the same pieces with collision nodes
models/fbx/             18 FBX files and the three palette PNGs (keep them together)
models/obj/             18 OBJ files with MTL and the palette PNGs
textures/               underhew-palette-ochre.png, -slate.png, -basalt.png (1024 x 1024)
scenes/                 sampler_cave.glb, a cliff with a cave mouth, a mine tunnel, a cave tunnel with a bend and a dead end, track, a cart, crystals and lamps, built from these pieces (25 placed pieces), with sampler_cave.json (pieces with position and rotation)
colliders.json, pieces.csv, thumbnails/ (JPG, 512 x 512), preview-sampler-cave.jpg
LICENSE.txt, README.txt, FILES.sha256

PIECES
cave_mouth, cave_cliff_straight, cavern_floor, cave_tunnel_straight, cave_tunnel_corner, cave_tunnel_end, mine_tunnel_straight, rail_straight_4m, rail_curve, minecart_ore_copper, crystal_cluster_medium, ore_node_copper, stalagmite_medium, lantern_hanging, torch_wall, crate_small, pickaxe, timber_set

THE GRID AND ORIGINS
- One unit is one metre. GLB: +Y is up and the front of every piece faces +Z.
- Every cell piece is 4 x 4 m with the origin at the cell centre. Place cell centres at 2 + 4 x n (for whole numbers n).
- Every tunnel opening has the same profile on the cell edge: 2.7 m wide, a flat floor 2.34 m wide at 0, a rounded roof 3 m high. cave_tunnel_straight and mine_tunnel_straight are open west (-X) and east (+X); cave_tunnel_corner is open west and north (the back, -Z); cave_tunnel_end is open west only. The cave mouth and the cliff cell have their rock face 1 m inside the front edge (+Z), 4 m high, and the tunnel runs in through the back edge.
- Track: gauge 0.6 m on the tunnel centre line, rail top 0.14 m above the floor; the minecart runs along X with its origin on the track centre line.
- Free-standing pieces: origin at the base centre. torch_wall: origin on the back face (fix it about 1.3 m up). lantern_hanging: origin at the top of its hook.
- pieces.csv lists every piece with its size and a placement note (compass words: west -X, east +X, south = front +Z, north = back -Z).

COLOURWAYS
All pieces share one 1024 x 1024 texture: flat colour swatches plus rock strata, gravel, dry-stone, firebrick, slab, plank, lagging and canvas patterns that run on across neighbouring pieces. It comes in three colourways with the same layout:
- ochre: warm sandy rock with blue crystals (built into the GLB files)
- slate: cool grey rock with green crystals
- basalt: dark rock with violet crystals
The rock, crystals and glowing fungus change; wood, iron, ore, cloth, food, fire and water stay the same. The files are named underhew-palette-ochre.png, -slate.png and -basalt.png, so they never clash with our other kits' palettes in one project. GLB files carry ochre inside: to switch, set the base colour texture of all three materials (and the emission texture of underhew_glow) to another palette file from textures/. FBX and OBJ files point to underhew-palette-ochre.png beside them.

MATERIALS
- underhew_palette: every surface (roughness 0.85).
- underhew_glow: crystals, the lantern panes and the torch flame (the palette texture is also the emission).
All single sided; cave and tunnel shells face inward, so from outside you look straight into them.

COLLISION
- models/glb-collision/ (13 of the 18 pieces): the same pieces plus collision nodes. Cave, tunnel, cavern, cliff and shaft cells (and the rope bridge) carry a copy of their own mesh named <piece>_col-colonly, which Godot 4 turns into a concave (trimesh) static collider; other pieces carry boxes named <piece>_colN-convcolonly. Godot imports these as static collision shapes and does not show them. In other tools, hide or delete the nodes whose names end in -colonly or -convcolonly, or use them as colliders.
- colliders.json: the same shapes as data (GLB axes, metres; boxes as center and size; "mesh" means use the piece's own mesh as a concave collider).
- Track, small hand tools, wall dressing, lanterns, torches, ore veins and chunks, small crystals and formations, moss, roots, puddles and table-top food have no collider, so they never snag a player or a cart.

WHAT WE TESTED
The same files are in the full kit, where we checked them in Blender 5.2 (re-import of every GLB, FBX and OBJ, materials per face), the glTF validator (0 errors), Godot 4.7.2 (import with 0 errors) and three.js 0.170.0. Not tested: Unity, Unreal, other engines.

Previews are rendered with simple lights, so your own lighting will look different.

Made by SM1RK. Read LICENSE.txt before you use the files.
