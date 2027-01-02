extends RefCounted
# Puts pieces of the kit, models and plain shapes together into one mesh with one material, and its collision into one shape.
# Metres, y up. A wall piece is 2 m wide and 3 m high, its outside on z = 0 and toward +z.
# For phones: each piece is taken at the coarsest detail that is off by less than OFF, and what a paint looks like is in the corners'
# colour (rgb: tint, alpha: which sheet of demo/town/sheets.png), so a house is one draw call.

const LOOK := "res://demo/town/town.tres"
const OFF := 0.5            # as ImporterMesh.get_surface_lod_size gives it
const FINER := {"DoorFrame_Round_WoodDark": 0.05, "DoorFrame_Flat_Brick": 0.2, "Window_Wide_Round1": 0.0, "Door_1_Round": 0.0, "Roof_Dormer_RoundTile": 0.96}      # where that shows
const SHADOW := 3600        # triangles at most of what throws the shadow
const SHADED := ["coffee_shop", "coffee_terrace", "house_stone", "house_timber", "house_tall"]
const PLAIN := "paint"      # no picture, coloured by corner
const PAINTS := {           # paint -> [sheet, tint]
	"paint": [0, Color.WHITE],
	"plaster": [1, Color.WHITE], "plaster_blue": [1, Color(0.3, 0.5, 0.82)], "plaster_rose": [1, Color(0.93, 0.72, 0.6)],
	"unevenbrick": [2, Color.WHITE], "brick": [7, Color.WHITE], "rocktrim": [6, Color.WHITE],
	"roundtiles": [3, Color(0.58, 0.36, 0.26)], "roundtiles_slate": [3, Color(0.4, 0.5, 0.58)], "roundtiles_moss": [3, Color(0.45, 0.48, 0.33)],
	"woodtrim": [4, Color(0.72, 0.66, 0.62)], "woodtrim_blue": [5, Color(0.2, 0.31, 0.45)],
	"planks": [8, Color(0.8, 0.74, 0.7)], "planks_blue": [9, Color(0.2, 0.31, 0.45)],
	"metalornaments": [0, Color(0.13, 0.13, 0.14)],
	"windowglass": [14, Color(0.11, 0.14, 0.18)], "windowglass_late": [15, Color(0.11, 0.14, 0.18)],
}

var kit := ""
var _pieces := {}
var _to := []               # positions, normals, uvs, colors, indices
var faces := PackedVector3Array()

func _init() -> void: _clear()
func _clear() -> void:
	_to = [PackedVector3Array(), PackedVector3Array(), PackedVector2Array(), PackedColorArray(), PackedInt32Array()]
	faces = PackedVector3Array()

func at(x: float, y: float, z: float, yaw := 0.0, size := Vector3.ONE, pitch := 0.0, roll := 0.0) -> Transform3D:
	return Transform3D(Basis.from_euler(Vector3(deg_to_rad(pitch), deg_to_rad(yaw), deg_to_rad(roll))) * Basis.from_scale(size), Vector3(x, y, z))

# A piece of the kit by name. swap: paint -> paint, for blue plaster or a roof of another colour
func put(piece: String, where: Transform3D, swap := {}, closed := false) -> void:
	for part in _load(kit.path_join(piece + ".gltf"), FINER.get(piece, OFF)):
		var paint: String = part[0].trim_prefix("MI_").to_lower().replace("woodtrim_wear", "woodtrim")
		paint = swap.get(paint, paint)
		if paint == "": continue
		_add(paint, part[1], part[2], where * part[3], Color.WHITE, closed)

# A model coloured by vertex
func size_of(piece: String) -> AABB:
	var box := AABB()
	for part in _load(kit.path_join(piece + ".gltf"), OFF):
		for p in part[1][Mesh.ARRAY_VERTEX]: box = box.expand(part[3] * p)
	return box

func model(file: String, where: Transform3D, tint := Color.WHITE) -> void:
	for part in _load(file, 0.02): _add(PLAIN, part[1], part[2], where * part[3], tint)

func box(size: Vector3, where: Transform3D, color: Color, solid_too := false, flat := false) -> void:
	var mesh := BoxMesh.new()
	mesh.size = size
	_add(PLAIN, mesh.get_mesh_arrays(), true, where, color, flat)
	if solid_too: solid(size, where)

# Without its underside, and without its top where that isn't seen
func round_(top: float, bottom: float, height: float, where: Transform3D, color: Color, sides := 8, lid := true) -> void:
	var mesh := CylinderMesh.new()
	mesh.top_radius = top; mesh.bottom_radius = bottom; mesh.height = height; mesh.radial_segments = sides; mesh.rings = 0
	mesh.cap_bottom = false; mesh.cap_top = lid
	_add(PLAIN, mesh.get_mesh_arrays(), true, where, color)

# Eight faces, or more where asked
func ball(radius: float, where: Transform3D, color: Color, sides := 4) -> void:
	var mesh := SphereMesh.new()
	mesh.radius = radius; mesh.height = radius * 2.0; mesh.radial_segments = sides; mesh.rings = 1 if sides < 6 else 2
	_add(PLAIN, mesh.get_mesh_arrays(), true, where, color)

func leaf(size: float, where: Transform3D, color: Color) -> void:
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = PackedVector3Array([Vector3(0, size * 0.6, 0), Vector3(size * 0.42, 0, 0.02), Vector3(0, -size * 0.6, 0), Vector3(-size * 0.42, 0, 0.02)])
	arrays[Mesh.ARRAY_NORMAL] = PackedVector3Array([Vector3(0, 0.3, 1), Vector3(0.5, 0, 1), Vector3(0, -0.3, 1), Vector3(-0.5, 0, 1)])
	arrays[Mesh.ARRAY_INDEX] = PackedInt32Array([0, 1, 2, 0, 2, 3])
	_add(PLAIN, arrays, true, where, color)

func ring(inner: float, outer: float, where: Transform3D, color: Color, sides := 8) -> void:
	var mesh := TorusMesh.new()
	mesh.inner_radius = inner; mesh.outer_radius = outer; mesh.rings = sides; mesh.ring_segments = 3
	_add(PLAIN, mesh.get_mesh_arrays(), true, where, color)

# Textured flat pieces that the kit has none of the right size for: uv in metres over two
func slab(size: Vector3, where: Transform3D, paint: String, scale := 0.5) -> void:
	var mesh := BoxMesh.new()
	mesh.size = size
	var arrays := mesh.get_mesh_arrays()
	var uvs := PackedVector2Array()
	for i in arrays[Mesh.ARRAY_VERTEX].size():
		var p: Vector3 = arrays[Mesh.ARRAY_VERTEX][i]
		var n: Vector3 = arrays[Mesh.ARRAY_NORMAL][i].abs()
		uvs.append((Vector2(p.x, p.z) if n.y > 0.5 else Vector2(p.z, -p.y) if n.x > 0.5 else Vector2(p.x, -p.y)) * scale)
	arrays[Mesh.ARRAY_TEX_UV] = uvs
	_add(paint, arrays, false, where)

# A floor or a beam: the boards run along its longest side. A beam is one board of them
func boards(size: Vector3, where: Transform3D, paint := "planks", flat := false) -> void:
	var long := size.max_axis_index()
	var thin := size.min_axis_index()
	var wide := 3 - long - thin
	var mesh := BoxMesh.new()
	mesh.size = size
	var arrays := mesh.get_mesh_arrays()
	var uvs := PackedVector2Array()
	for i in arrays[Mesh.ARRAY_VERTEX].size():
		var p: Vector3 = arrays[Mesh.ARRAY_VERTEX][i]
		var n: Vector3 = arrays[Mesh.ARRAY_NORMAL][i].abs()
		var across := thin if n.max_axis_index() == wide else wide
		uvs.append(Vector2(p[long] * 0.5, (0.01 + 0.23 * (p[across] / size[across] + 0.5)) if size[across] < 0.3 else p[across] * 0.9))
	arrays[Mesh.ARRAY_TEX_UV] = uvs
	_add(paint, arrays, false, where, Color.WHITE, flat)

func solid(size: Vector3, where: Transform3D) -> void:
	var mesh := BoxMesh.new()
	mesh.size = size
	for p in mesh.get_faces(): faces.append(where * p)

# Both slopes of a roof whose ridge runs along z
func solid_roof(half: float, eaves: float, ridge: float, from: float, to: float) -> void:
	var a := [Vector3(-half, eaves, from), Vector3(-half, eaves, to), Vector3(0, ridge, to), Vector3(0, ridge, from)]
	for side in [1.0, -1.0]:
		var p := a.map(func(v: Vector3) -> Vector3: return Vector3(v.x * side, v.y, v.z))
		for i in [0, 1, 2, 0, 2, 3]: faces.append(p[i])
	for z in [from, to]:
		for p in [Vector3(-half, eaves, z), Vector3(half, eaves, z), Vector3(0, ridge, z)]: faces.append(p)

func _load(file: String, off: float) -> Array:
	if _pieces.has(file): return _pieces[file]
	var parts := []
	var doc := GLTFDocument.new()
	var state := GLTFState.new()
	if doc.append_from_file(file, state) != OK: push_error("No " + file); return parts
	var root := doc.generate_scene(state)
	for node in root.find_children("*", "", true, false) + [root]:
		if not (node is MeshInstance3D or node is ImporterMeshInstance3D): continue
		var from: ImporterMesh = node.mesh if node is ImporterMeshInstance3D else ImporterMesh.from_mesh(node.mesh)
		var mesh := ImporterMesh.new()
		for i in from.get_surface_count(): mesh.add_surface(Mesh.PRIMITIVE_TRIANGLES, from.get_surface_arrays(i), [], {}, from.get_surface_material(i), "")
		mesh.generate_lods(60.0, 25.0, [])
		var where := Transform3D.IDENTITY
		var up: Node = node
		while up is Node3D:
			where = up.transform * where
			up = up.get_parent()
		for i in mesh.get_surface_count():
			var material := mesh.get_surface_material(i)
			var arrays := mesh.get_surface_arrays(i)
			for lod in mesh.get_surface_lod_count(i):
				if mesh.get_surface_lod_size(i, lod) <= off: arrays[Mesh.ARRAY_INDEX] = mesh.get_surface_lod_indices(i, lod)
			parts.append([material.resource_name if material else "", arrays, false, where])
	root.free()
	_pieces[file] = parts
	return parts

# closed: nobody gets inside, so what looks inward is left out
func _add(paint: String, arrays: Array, plain: bool, where: Transform3D, tint := Color.WHITE, closed := false) -> void:
	if not PAINTS.has(paint): push_error("No paint " + paint); return
	var positions: PackedVector3Array = arrays[Mesh.ARRAY_VERTEX]
	var normals: PackedVector3Array = arrays[Mesh.ARRAY_NORMAL]
	var turned := where.basis.inverse().transposed()
	var colors = arrays[Mesh.ARRAY_COLOR]
	var uvs = arrays[Mesh.ARRAY_TEX_UV]
	var linear: Color = (tint * PAINTS[paint][1]).srgb_to_linear()
	var order: PackedInt32Array = arrays[Mesh.ARRAY_INDEX] if arrays[Mesh.ARRAY_INDEX] else PackedInt32Array(range(positions.size()))
	var flip := where.basis.determinant() < 0.0      # mirrored pieces are turned inside out
	var new := {}
	for i in range(0, order.size(), 3):
		if closed:
			var middle := (positions[order[i]] + positions[order[i + 1]] + positions[order[i + 2]]) / 3.0
			if middle.z < -0.2 or normals[order[i]].z < -0.7: continue
		for j in ([0, 2, 1] if flip else [0, 1, 2]):
			var k := order[i + j]
			if not new.has(k):
				new[k] = _to[0].size()
				_to[0].append(where * positions[k])
				_to[1].append((turned * normals[k]).normalized())
				_to[2].append(uvs[k] if uvs and PAINTS[paint][0] in range(1, 10) else Vector2.ZERO)
				var color: Color = colors[k] * linear if colors and not plain else linear
				color.a = PAINTS[paint][0] / 15.0
				_to[3].append(color)
			_to[4].append(new[k])

func save(name: String) -> void:
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = _to[0]
	arrays[Mesh.ARRAY_NORMAL] = _to[1]
	arrays[Mesh.ARRAY_TEX_UV] = _to[2]
	arrays[Mesh.ARRAY_COLOR] = _to[3]
	arrays[Mesh.ARRAY_INDEX] = _to[4]
	var made := ImporterMesh.new()
	made.add_surface(Mesh.PRIMITIVE_TRIANGLES, arrays, [], {}, load(LOOK), name)
	made.generate_lods(60.0, 25.0, [])
	var mesh: ArrayMesh = made.get_mesh()
	ResourceSaver.save(mesh, "res://demo/town/meshes/%s.res" % name, ResourceSaver.FLAG_COMPRESS)
	# What throws the shadow is coarser and has no paint: it is drawn once for every split of the sun
	var coarse := []
	coarse.resize(Mesh.ARRAY_MAX)
	var use: PackedInt32Array = _to[4]
	for i in made.get_surface_lod_count(0): if use.size() > SHADOW * 3: use = made.get_surface_lod_indices(0, i)
	var kept := {}
	var corners := PackedVector3Array()
	var order := PackedInt32Array()
	for i in use:
		var p: Vector3 = _to[0][i].snappedf(0.001)
		if not kept.has(p): kept[p] = corners.size(); corners.append(p)
		order.append(kept[p])
	coarse[Mesh.ARRAY_VERTEX] = corners
	coarse[Mesh.ARRAY_INDEX] = order
	var dark := ArrayMesh.new()
	dark.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, coarse)
	dark.set_meta("triangles", order.size() / 3)
	if SHADED.has(name): ResourceSaver.save(dark, "res://demo/town/meshes/%s_shadow.res" % name, ResourceSaver.FLAG_COMPRESS)
	if not faces.is_empty():
		var shape := ConcavePolygonShape3D.new()
		shape.backface_collision = true
		shape.set_faces(faces)
		ResourceSaver.save(shape, "res://demo/town/meshes/%s_shape.res" % name, ResourceSaver.FLAG_COMPRESS)
	var lods := []
	for i in made.get_surface_lod_count(0): lods.append(made.get_surface_lod_indices(0, i).size() / 3)
	print("%s: %d triangles, %d corners, further off %s" % [name, _to[4].size() / 3, _to[0].size(), lods])
	_clear()
