extends SceneTree
# The kit: https://opengameart.org/content/medieval-village-megakit (Standard, free). Its pictures are drawn by tools/town/pixel_sheets.py.
# The houses of the town out of Quaternius' Medieval Village MegaKit (CC0) and Artheria-Architect's models, each baked into one mesh.
#   godot --headless --path . -s tools/town/houses.gd -- kit=<the kit's glTF folder> props=<Artheria-Architect/assets/props> [only=coffee]
# Fronts look along +z. Ground floor at y 0, storeys 3 m.

const Kit := preload("res://tools/town/kit.gd")
const CREAM := Color("efe3c8")
const RED := Color("a8322a")
const BLUE := Color("27466e")
const GOLD := Color("d9ae52")
const IRON := Color("2b2b2e")
const GREEN := Color("7fae94")
const CANE := Color("b98a4e")
const OAK := Color("6b4428")
const DARK := Color("3c2617")
const BRASS := Color("c08f3e")
const COPPER := Color("b0633a")
const LEAF := Color("4f7a35")

var k: RefCounted
var props := ""
var closed := false          # nobody gets in: its inside is left out

func _init() -> void:
	k = Kit.new()
	var only := ""
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("kit="): k.kit = arg.trim_prefix("kit=")
		if arg.begins_with("props="): props = arg.trim_prefix("props=")
		if arg.begins_with("only="): only = arg.trim_prefix("only=")
	if only in ["", "coffee"]:
		coffee_shell(); k.save("coffee_shop")
		coffee_inside(); k.save("coffee_inside")
		coffee_terrace(); k.save("coffee_terrace")
		k.put("Door_1_Round", k.at(0, 0, 0), {"windowglass": ""}); k.save("coffee_door")
		coffee_cup(0, 0, 0); k.save("coffee_cup")
	if only in ["", "houses"]:
		stone_house(); k.save("house_stone")
		timber_house(); k.save("house_timber")
		tall_house(); k.save("house_tall")
	quit()

func prop(name: String, where: Transform3D, tint := Color.WHITE) -> void: k.model(props.path_join(name + ".glb"), where, tint)

# One module of wall with its body. open: the part of it one can go through
func wall(piece: String, x: float, y: float, z: float, yaw: float, swap := {}, open := false, shut := closed) -> void:
	var where: Transform3D = k.at(x, y, z, yaw)
	if piece == "Timbered":
		piece = "Wall_Plaster_Straight"
		for side in [-0.93, 0.93]: k.boards(Vector3(0.16, 2.9, 0.07), where * k.at(side, 1.5, 0.03), "planks", true)
		for up in [0.1, 1.15, 2.9]: k.boards(Vector3(2.0, 0.17, 0.08), where * k.at(0, up, 0.035), "planks", true)
		var lean := 50.0 if int(floor(absf(x + z + y))) % 4 < 2 else -50.0
		k.boards(Vector3(0.15, 2.0, 0.06), where * k.at(0, 2.02, 0.025, 0, Vector3.ONE, 0, lean * 0.84), "planks", true)
		for turn in [-62.0, 62.0]: k.boards(Vector3(0.12, 1.85, 0.05), where * k.at(0, 0.62, 0.02, 0, Vector3.ONE, 0, turn), "planks", true)
	k.put(piece, where, swap, shut)
	if not open:
		k.solid(Vector3(2, 3, 0.4), where * k.at(0, 1.5, -0.11))
		return
	for side in [-1.0, 1.0]: k.solid(Vector3(0.45, 3, 0.4), where * k.at(side * 0.775, 1.5, -0.11))
	k.solid(Vector3(2, 0.6, 0.4), where * k.at(0, 2.7, -0.11))

func window(kind: String, x: float, y: float, z: float, yaw: float, swap := {}, shutters := "") -> void:
	k.put("Window_" + kind, k.at(x, y, z, yaw), swap, closed)
	if shutters != "": k.put("WindowShutters_" + shutters, k.at(x, y, z, yaw), swap)

func corners(half: float, back: float, front: float, y: float, piece: String) -> void:
	for c in [[half, front, 0.0], [-half, front, -90.0], [-half, back, 180.0], [half, back, 90.0]]: 
		if piece == "Corner_Exterior_Brick": k.slab(Vector3(0.5, 3.0, 0.5), k.at(c[0] - signf(c[0]) * 0.17, y + 1.5, c[1] - signf(c[1] - (front + back) * 0.5) * 0.17), "brick", 0.5)
		else: k.put(piece, k.at(c[0], y, c[1], c[2]))

# A box of earth with flowers, on a sill or a rail
func flowers(x: float, y: float, z: float, yaw: float, long := 1.3) -> void:
	var where: Transform3D = k.at(x, y, z, yaw)
	k.box(Vector3(long, 0.2, 0.22), where, OAK)
	var n := int(long / 0.24)
	for i in n:
		var side := -long * 0.5 + 0.13 + i * (long - 0.26) / (n - 1)
		k.ball(0.17 + 0.03 * (i % 3), where * k.at(side, 0.15, 0.02 * (i % 2), i * 37), LEAF.lightened(0.07 * (i % 3)))
		for j in 2: k.leaf(0.12, where * k.at(side - 0.06 + j * 0.12, 0.26 + 0.05 * (j % 2), 0.17, 0, Vector3.ONE, -35), [RED.lightened(0.15), Color("e9d9e0"), Color("d8688c")][(i + j) % 3])

# Leaves of four corners, hanging in strands. Solid: cut-out ones cost a phone far more than these few triangles
func vine(wide: float, long: float, x: float, y: float, z: float, yaw: float) -> void:
	var where: Transform3D = k.at(x, y, z, yaw)
	var dice := RandomNumberGenerator.new()
	dice.seed = int(absf(x * 31.0 + z * 7.0) * 10.0)
	for i in int(wide * long * 22.0):
		var down := pow(dice.randf(), 1.4)
		k.leaf(dice.randf_range(0.14, 0.24), where * k.at(dice.randf_range(-0.5, 0.5) * wide * (1.0 - down * 0.7) + 0.12 * sin(down * 9.0), -down * long, dice.randf_range(0.04, 0.12), dice.randf_range(-35, 35), Vector3.ONE, dice.randf_range(-30, 10), dice.randf() * 360), LEAF.darkened(dice.randf() * 0.3).lightened(dice.randf() * 0.15))

# A sign on an iron arm that stands out from the wall along +z of where
func sign_(where: Transform3D, color: Color, badge: Callable) -> void:
	k.box(Vector3(0.05, 0.05, 1.15), where * k.at(0, 0, 0.55), IRON)
	k.box(Vector3(0.05, 0.5, 0.05), where * k.at(0, -0.15, 0.03), IRON)
	k.box(Vector3(0.035, 0.035, 0.6), where * k.at(0, -0.2, 0.26, 0, Vector3.ONE, -42), IRON)
	k.ring(0.05, 0.085, where * k.at(0, 0.0, 1.16, 0, Vector3.ONE, 0, 90), IRON, 6)
	for z in [0.4, 0.95]: k.box(Vector3(0.02, 0.16, 0.02), where * k.at(0, -0.1, z), IRON)
	var board: Transform3D = where * k.at(0, -0.55, 0.675)
	k.box(Vector3(0.05, 0.74, 0.8), board, color)
	k.box(Vector3(0.04, 0.3, 0.56), board * k.at(0, -0.36, 0, 0, Vector3.ONE, 45), color)
	for side in [-1.0, 1.0]:
		k.box(Vector3(0.02, 0.03, 0.72), board * k.at(side * 0.03, 0.32, 0), GOLD)
		for z in [-0.36, 0.36]: k.box(Vector3(0.02, 0.66, 0.03), board * k.at(side * 0.03, 0, z), GOLD)
		badge.call(board * k.at(side * 0.03, 0, 0, 90 * side))

# Seen from its +z, flat: a cup with steam
func cup_badge(w: Transform3D) -> void:
	k.round_(0.17, 0.11, 0.2, w * k.at(0, -0.09, 0, 0, Vector3(1, 1, 0.15)), CREAM)
	k.ring(0.04, 0.075, w * k.at(0.19, -0.07, 0, 0, Vector3.ONE, 90), CREAM, 8)
	k.box(Vector3(0.44, 0.03, 0.03), w * k.at(0, -0.21, 0), GOLD)
	for x in [-0.08, 0.0, 0.08]:
		k.box(Vector3(0.022, 0.09, 0.02), w * k.at(x - 0.012, 0.09, 0, 0, Vector3.ONE, 0, 22), CREAM)
		k.box(Vector3(0.022, 0.09, 0.02), w * k.at(x - 0.012, 0.165, 0, 0, Vector3.ONE, 0, -22), CREAM)

# Cloth in stripes, hung from the wall and out over the street
func awning(where: Transform3D, wide: float, deep: float, drop: float) -> void:
	var n := int(wide / 0.28) | 1
	var each := wide / n
	var lean := rad_to_deg(atan2(drop, deep))
	var long := sqrt(deep * deep + drop * drop)
	for i in n:
		var x := -wide * 0.5 + each * (i + 0.5)
		var color := RED if i % 2 == 0 else CREAM
		k.box(Vector3(each, 0.025, long), where * k.at(x, -drop * 0.5, deep * 0.5, 0, Vector3.ONE, lean), color)
		k.box(Vector3(each, 0.2, 0.02), where * k.at(x, -drop - 0.09, deep), color)
		k.round_(each * 0.5, each * 0.5, 0.02, where * k.at(x, -drop - 0.19, deep, 0, Vector3.ONE, 90), color, 8)
	for side in [-1.0, 1.0]: k.box(Vector3(0.035, 0.035, long), where * k.at(side * wide * 0.5, -drop * 0.5 - 0.04, deep * 0.5, 0, Vector3.ONE, lean), IRON)
	k.solid(Vector3(wide, 0.06, long), where * k.at(0, -drop * 0.5, deep * 0.5, 0, Vector3.ONE, lean))

func lemons(where: Transform3D, long: float, seed_: int) -> void:
	var dice := RandomNumberGenerator.new()
	dice.seed = seed_
	for i in int(long * 9.0):
		var p := Vector3(dice.randf_range(-0.5, 0.5) * long, dice.randf_range(-0.16, 0.12), dice.randf_range(-0.05, 0.14))
		p.y -= 0.1 * sin((p.x / long + 0.5) * PI * 3.0)
		k.ball(dice.randf_range(0.09, 0.16), where * k.at(p.x, p.y, p.z, dice.randf() * 360, Vector3(1, 0.7, 1)), LEAF.darkened(dice.randf() * 0.25).lightened(dice.randf() * 0.12))
		if i % 3 == 0: k.ball(0.05, where * k.at(p.x + 0.04, p.y - 0.1, p.z + 0.1, 0, Vector3(1, 1.3, 1)), Color("f0c63a"))

func balcony(x: float, y: float, z: float, yaw: float, wide: float, deep: float, kind: String) -> void:
	var w: Transform3D = k.at(x, y, z, yaw)
	k.boards(Vector3(wide, 0.12, deep), w * k.at(0, -0.05, deep * 0.5))
	k.solid(Vector3(wide, 0.12, deep), w * k.at(0, -0.05, deep * 0.5))
	k.put(kind, w * k.at(0, 0, deep - 0.5, 0, Vector3(wide * 0.5, 1, 0.5)))
	k.solid(Vector3(wide, 1.0, 0.1), w * k.at(0, 0.5, deep - 0.02))
	for side in [-1.0, 1.0]:
		k.put(kind, w * k.at(side * (wide * 0.5 - 0.5), 0, deep * 0.5, 90 * side, Vector3(deep * 0.5, 1, 0.5)))
		k.solid(Vector3(0.1, 1.0, deep), w * k.at(side * wide * 0.5, 0.5, deep * 0.5))
		k.put("Roof_Support2", w * k.at(side * (wide * 0.5 - 0.15), -0.12, 0, 0, Vector3(1.2, 1.1, deep * 1.2)))

# The ridge along z. The boards at the gables are all the wood one sees of it
func roof(wide: int, deep: int, where: Transform3D, swap := {}) -> void:
	var mine := swap.duplicate()
	mine["woodtrim"] = ""
	k.put("Roof_RoundTiles_%dx%d" % [wide, deep], where, mine)
	var box: AABB = k.size_of("Roof_RoundTiles_%dx%d" % [wide, deep])
	var half := box.size.x * 0.5
	var high := box.size.y - 0.3
	var long := sqrt(half * half + high * high)
	for side in [-1.0, 1.0]:
		var slope: Transform3D = where * k.at(side * half * 0.5, box.position.y + high * 0.5, 0, 0, Vector3.ONE, 0, -side * rad_to_deg(atan2(high, half)))
		k.boards(Vector3(long - 0.1, 0.05, box.size.z - 0.3), slope * k.at(0, -0.3, 0))
		for end in [-1.0, 1.0]: k.boards(Vector3(long, 0.28, 0.1), slope * k.at(0, -0.1, end * (box.size.z * 0.5 - 0.1)), "woodtrim")

# ---------- the coffee shop: 6 m to the square, 10 m along the lane (-x) ----------
func coffee_shell() -> void:
	var blue := {"plaster": "plaster_blue", "woodtrim": "woodtrim_blue", "windowglass": ""}
	var clear := {"windowglass": ""}
	var shop := {"windowglass": "windowglass_late"}
	# Ground floor
	wall("Wall_Plaster_Window_Wide_Round", -2, 0, 5, 0, blue)
	wall("Wall_Plaster_Door_Round", 0, 0, 5, 0, blue, true)
	wall("Wall_Plaster_Window_Wide_Round", 2, 0, 5, 0, blue)
	k.put("DoorFrame_Round_WoodDark", k.at(0, 0, 5), blue)
	for x in [-2, 2]: window("Wide_Round1", x, 0, 5, 0, blue)
	for z in [4.0, 2.0, 0.0, -2.0, -4.0]:
		var hatch: bool = z == 0.0
		var lit: bool = z == 4.0 or z == -2.0
		wall("Wall_UnevenBrick_Window_Wide_Flat" if hatch or lit or z == 2.0 else "Wall_UnevenBrick_Straight", -3, 0, z, -90, {}, hatch)
		if hatch: k.solid(Vector3(0.4, 1.0, 2), k.at(-2.89, 0.5, z))
		if lit or z == 2.0: window("Wide_Flat1", -3, 0, z, -90, clear)
		wall("Wall_UnevenBrick_Straight" if z < 2.0 else "Wall_UnevenBrick_Window_Thin_Round", 3, 0, z, 90)
		if z >= 2.0: window("Thin_Round1", 3, 0, z, 90, shop)
	for x in [-2, 0, 2]: wall("Wall_UnevenBrick_Straight", x, 0, -5, 180)
	corners(3, -5, 5, 0, "Corner_Exterior_Brick")
	# First floor: the reading room
	wall("Wall_Plaster_Window_Wide_Round", -2, 3, 5, 0)
	wall("Wall_Plaster_Door_Round", 0, 3, 5, 0, {}, true)
	wall("Wall_Plaster_Window_Wide_Round", 2, 3, 5, 0)
	k.put("DoorFrame_Round_WoodDark", k.at(0, 3, 5))
	k.put("Door_1_Round", k.at(-0.5, 3, 4.9, 105), clear)
	for x in [-2, 2]: window("Wide_Round1", x, 3, 5, 0, clear)
	# The second: somebody's home
	closed = true
	wall("Wall_Plaster_Window_Thin_Round", -2, 6, 5, 0)
	wall("Wall_Plaster_Window_Wide_Flat2", 0, 6, 5, 0)
	wall("Wall_Plaster_Window_Thin_Round", 2, 6, 5, 0)
	for x in [-2, 2]: window("Thin_Round1", x, 6, 5, 0, shop)
	window("Wide_Flat1", 0, 6, 5, 0, shop)
	for floor_ in [3.0, 6.0]:
		closed = floor_ > 3.0
		for z in [4.0, 2.0, 0.0, -2.0, -4.0]:
			var seen: bool = z in [4.0, 0.0, -4.0] if floor_ == 3.0 else z in [2.0, -2.0]
			wall("Wall_Plaster_Window_Wide_Flat" if seen else "Timbered", -3, floor_, z, -90)
			if seen: window("Wide_Flat1", -3, floor_, z, -90, clear if floor_ == 3.0 else shop, "Wide_Flat_Open" if floor_ == 6.0 else "")
			wall("Timbered" if z in [4.0, 0.0, -4.0] else "Wall_Plaster_Straight", 3, floor_, z, 90)
		for x in [-2, 0, 2]: wall("Timbered" if x != 0 else "Wall_Plaster_Straight", x, floor_, -5, 180)
		corners(3, -5, 5, floor_, "Corner_Exterior_Wood")
	closed = false
	# Roof
	roof(6, 10, k.at(0, 9, 0))
	k.put("Roof_Front_Brick6", k.at(0, 9, 5), {}, true)
	k.put("Roof_Front_Brick6", k.at(0, 9, -5, 180), {}, true)
	k.put("Roof_Dormer_RoundTile", k.at(-2.55, 9.1, 1.0, 180), shop)
	k.put("Prop_Chimney", k.at(-1.3, 10.6, -2.9, 0, Vector3(0.9, 1.1, 0.9)))
	k.solid(Vector3(0.9, 3.5, 0.9), k.at(-1.3, 12.3, -2.9))
	k.solid_roof(4.0, 8.35, 13.85, -5.6, 5.6)
	# Floors. The stairs come up along the blank wall
	k.boards(Vector3(5.5, 0.1, 9.5), k.at(0, -0.03, 0)); k.solid(Vector3(6, 0.3, 10), k.at(0, -0.13, 0))
	for part in [[Vector3(3.65, 0.16, 9.5), -0.925, 0.0], [Vector3(1.85, 0.16, 4.05), 1.825, 2.7], [Vector3(1.85, 0.16, 0.6), 1.825, -4.4]]:
		k.boards(part[0], k.at(part[1], 2.92, part[2])); k.solid(part[0], k.at(part[1], 2.92, part[2]))
	k.boards(Vector3(5.5, 0.16, 9.5), k.at(0, 5.92, 0)); k.solid(Vector3(5.5, 0.16, 9.5), k.at(0, 5.92, 0))
	for z in [-3.2, -1.2, 0.9, 3.0]:
		for y in [2.76, 5.76]: k.boards(Vector3(5.4 if y > 3.0 or z > 0.5 else 3.5, 0.2, 0.18), k.at(0 if y > 3.0 or z > 0.5 else -0.95, y, z))
	# The front step, the balconies, the awnings
	k.put("Prop_ExteriorBorder_Straight1", k.at(0, -0.1, 5.0)); k.solid(Vector3(2, 0.12, 0.7), k.at(0, -0.04, 5.35))
	balcony(0, 3, 5.05, 0, 2.6, 1.15, "Balcony_Simple_Straight")
	balcony(-3.05, 6, 0, -90, 3.0, 0.9, "Balcony_Cross_Straight")
	for z in [-1.0, 1.0]: flowers(-4.1, 6.95, z * 0.75, -90, 1.2)
	flowers(0, 3.95, 6.28, 0, 2.2)
	for x in [-2, 2]: flowers(x, 6.95, 5.2, 0, 1.0); flowers(x, 3.88, 5.22, 0, 1.3)
	awning(k.at(-1.95, 2.9, 5.1), 2.0, 1.25, 0.55)
	awning(k.at(1.95, 2.9, 5.1), 2.0, 1.25, 0.55)
	awning(k.at(-3.1, 2.95, 0, -90), 2.3, 1.1, 0.5)
	# The hatch: a counter to the lane with its shutters back
	k.boards(Vector3(1.9, 0.09, 0.85), k.at(-3.1, 1.0, 0, -90)); k.solid(Vector3(1.9, 0.09, 0.85), k.at(-3.1, 1.0, 0, -90))
	for z in [-0.75, 0.75]: k.put("Roof_Support2", k.at(-3.05, 0.95, z, -90, Vector3(1, 1, 0.7)))
	k.put("WindowShutters_Wide_Flat_Open", k.at(-3, 0, 0, -90), {"woodtrim": "woodtrim_blue"})
	sign_(k.at(-2.85, 5.1, 5.05), BLUE, cup_badge)
	lemons(k.at(0, 2.75, 5.3), 1.9, 4)
	lemons(k.at(-2.95, 2.95, 5.25, 0), 1.2, 9)
	lemons(k.at(2.9, 2.95, 5.25, 0), 1.2, 8)
	vine(1.3, 2.4, -3.05, 5.6, -3.0, -90)
	vine(0.9, 1.9, 2.75, 5.9, 5.1, 0)

func table(x: float, z: float, y := 0.0) -> void:
	k.round_(0.4, 0.4, 0.035, k.at(x, y + 0.74, z), GREEN, 12)
	k.ring(0.385, 0.415, k.at(x, y + 0.735, z), BRASS, 12)
	k.round_(0.03, 0.03, 0.7, k.at(x, y + 0.38, z), IRON, 6)
	for i in 3: k.box(Vector3(0.04, 0.035, 0.3), k.at(x, y + 0.03, z, i * 120) * k.at(0, 0, 0.14), IRON)
	k.solid(Vector3(0.6, 0.76, 0.6), k.at(x, y + 0.38, z))

# Woven, with a round back. Whoever sits on it looks along -z
func cafe_chair(w: Transform3D) -> void:
	k.round_(0.22, 0.21, 0.04, w * k.at(0, 0.465, 0), CANE, 8)
	k.round_(0.185, 0.185, 0.01, w * k.at(0, 0.488, 0), CREAM, 8)
	for x in [-0.16, 0.16]:
		k.round_(0.016, 0.014, 0.46, w * k.at(x, 0.23, -0.14, 0, Vector3.ONE, 5), CANE, 3, false)
		k.round_(0.016, 0.014, 0.98, w * k.at(x, 0.48, 0.19, 0, Vector3.ONE, 3), CANE, 3)
	k.box(Vector3(0.36, 0.045, 0.03), w * k.at(0, 0.94, 0.215), CANE)
	for i in 4: k.box(Vector3(0.31, 0.055, 0.012), w * k.at(0, 0.65 + i * 0.066, 0.2 + i * 0.004), DARK if i % 2 else CREAM)

func coffee_cup(x: float, y: float, z: float) -> void:
	k.round_(0.075, 0.05, 0.012, k.at(x, y + 0.006, z), CREAM, 8)
	k.round_(0.042, 0.028, 0.055, k.at(x, y + 0.04, z), CREAM, 6)
	k.round_(0.036, 0.036, 0.004, k.at(x, y + 0.067, z), Color("4a2a16"), 6)
	k.box(Vector3(0.03, 0.03, 0.01), k.at(x + 0.048, y + 0.04, z), CREAM)

func barrel_pot(x: float, z: float, y := 0.0, size := 1.0) -> void:
	k.round_(0.24 * size, 0.18 * size, 0.38 * size, k.at(x, y + 0.19 * size, z), Color("9c5a3c"), 8)
	for i in 5:
		var a := i * 2.4
		k.ball(0.17 * size, k.at(x + cos(a) * 0.13 * size, y + (0.48 + 0.07 * (i % 3)) * size, z + sin(a) * 0.13 * size), LEAF.lightened(0.05 * (i % 3)), 6)
	k.solid(Vector3(0.4, 0.7, 0.4) * size, k.at(x, y + 0.35 * size, z))

# What stands on the square in front of it. z from the front of the house
func coffee_terrace() -> void:
	for t in [[-2.3, 7.3], [1.9, 7.2], [-0.5, 9.0], [-2.9, 9.6], [2.3, 9.4]]:
		table(t[0], t[1])
		coffee_cup(t[0] + 0.16, 0.76, t[1] + 0.1)
	for c in seats(): cafe_chair(k.at(c[0], 0, c[1], c[2]))
	prop("props/bread", k.at(-2.45, 0.76, 7.2, 30)); coffee_cup(1.72, 0.76, 7.3)
	# The board at the door
	for side in [-1.0, 1.0]:
		var b: Transform3D = k.at(1.05, 0.0, 6.55, 20) * k.at(0, 0.5, side * 0.15, 0, Vector3.ONE, -side * 14)
		k.box(Vector3(0.62, 1.0, 0.03), b, OAK)
		k.box(Vector3(0.52, 0.8, 0.02), b * k.at(0, 0.04, side * 0.014), Color("22282a"))
	k.solid(Vector3(0.6, 1, 0.3), k.at(1.05, 0.5, 6.55, 20))
	for p in [[-3.0, 5.55, 1.0], [3.0, 5.55, 1.0], [-3.9, 11.0, 1.2], [3.5, 11.0, 1.2], [-3.6, 2.3, 0.9], [-3.6, -2.1, 0.9]]: barrel_pot(p[0], p[1], 0, p[2])
	prop("props/streetLamp", k.at(-4.3, 0, 6.0, 90, Vector3.ONE * 1.15)); k.solid(Vector3(0.25, 3, 0.25), k.at(-4.3, 1.5, 6.0))
	prop("tavern/tavern-barrel", k.at(-3.65, 0, -4.2)); prop("props/sackPile", k.at(-3.7, 0, -3.2, -90)); k.solid(Vector3(0.8, 0.8, 1.9), k.at(-3.65, 0.4, -3.7))

# Where one may sit outside: x, z and the turn. The scene of the corner has its spots in the same places
func seats() -> Array: return [[-2.3, 8.0, 0], [-3.05, 7.2, -90], [1.9, 7.9, 0], [2.65, 7.1, 90], [-0.5, 9.7, 0], [-1.25, 9.0, -90], [-2.9, 10.3, 0], [-3.65, 9.6, -90], [2.3, 10.1, 0], [3.05, 9.4, 90]]

func coffee_inside() -> void:
	# The stairs
	k.put("Stair_Interior_Simple", k.at(1.84, 0, -3.95, 180))
	k.solid(Vector3(1.66, 0.12, 5.48), k.at(1.84, 1.43, -1.68, 0, Vector3.ONE, -33.3))
	for z in 8: k.box(Vector3(0.05, 0.95, 0.05), k.at(0.97, 3.47, -4.0 + z * 0.65), DARK)
	k.boards(Vector3(0.08, 0.07, 4.7), k.at(0.97, 3.96, -1.7)); k.solid(Vector3(0.08, 1, 4.7), k.at(0.97, 3.5, -1.7))
	# The counter, the machine on it, and the wall behind
	k.boards(Vector3(0.55, 1.0, 3.3), k.at(-1.05, 0.5, -0.35), "planks_blue"); k.boards(Vector3(0.72, 0.06, 3.45), k.at(-1.05, 1.03, -0.35))
	k.solid(Vector3(0.7, 1.06, 3.4), k.at(-1.05, 0.53, -0.35))
	machine(k.at(-1.05, 1.06, -1.35, 90))
	for i in 3: coffee_cup(-0.95 - 0.13 * (i % 2), 1.06, -0.35 + i * 0.2)
	for i in 3: prop("props/bread", k.at(-1.1, 1.09, 0.55 + i * 0.22, 40 * i))
	k.box(Vector3(0.4, 0.02, 0.75), k.at(-1.1, 1.07, 0.78), OAK)
	prop("props/cheese", k.at(-1.0, 1.06, 1.15))
	for y in [1.5, 1.95]:
		k.boards(Vector3(0.28, 0.04, 1.7), k.at(-2.54, y, -2.05))
		for i in 7: k.round_(0.07, 0.07, 0.17, k.at(-2.54, y + 0.105, -2.75 + i * 0.23), [CREAM, BLUE, COPPER][i % 3], 8)
	roaster(k.at(-2.1, 0, -2.75, 90))
	prop("props/sackPile", k.at(-2.2, 0, 1.45, 90, Vector3.ONE * 0.8))
	# By the fire
	prop("tavern/tavern-fireplace", k.at(-1.2, 0, -4.25, 0, Vector3(0.8, 0.9, 0.8))); k.solid(Vector3(2.0, 2.4, 0.7), k.at(-1.2, 1.2, -4.35))
	prop("furniture/rug", k.at(-0.6, 0.03, -3.05, 0, Vector3(0.9, 1, 0.8)))
	# Tables
	for t in [[-1.75, 3.3], [1.75, 3.35], [1.8, 1.55]]:
		table(t[0], t[1]); coffee_cup(t[0] - 0.12, 0.76, t[1] + 0.12)
	for c in inside_seats(): cafe_chair(k.at(c[0], 0, c[1], c[2]))
	prop("furniture/books", k.at(1.9, 0.76, 3.2, 20))
	k.boards(Vector3(1.9, 0.44, 0.42), k.at(-1.75, 0.24, 4.42), "planks_blue"); k.box(Vector3(1.85, 0.07, 0.42), k.at(-1.75, 0.47, 4.42), RED.darkened(0.15)); k.solid(Vector3(1.9, 0.5, 0.42), k.at(-1.75, 0.25, 4.42))
	for at_ in [[0.0, 3.2], [-1.05, -0.3], [1.75, 1.6]]:
		k.box(Vector3(0.015, 0.42, 0.015), k.at(at_[0], 2.6, at_[1]), IRON); k.round_(0.06, 0.2, 0.16, k.at(at_[0], 2.34, at_[1]), BRASS, 6); k.ball(0.07, k.at(at_[0], 2.26, at_[1]), Color(1, 0.85, 0.55))
	board(k.at(-2.6, 1.95, 1.9, 90), 1.3, 0.8)
	# The reading room
	for x in [-2.1, -1.05, 0.0]: bookshelf(k.at(x, 3, -4.42)); k.solid(Vector3(1, 1.9, 0.5), k.at(x, 3.95, -4.42))
	for z in [-2.0, 2.0]: bookshelf(k.at(-2.42, 3, z, 90)); k.solid(Vector3(0.5, 1.9, 1), k.at(-2.42, 3.95, z))
	prop("furniture/rug", k.at(-0.9, 3.01, -1.2, 90, Vector3(1.3, 1, 1.3)))
	prop("furniture/table", k.at(-1.9, 3, 3.9, 0, Vector3(1.3, 1, 0.9))); k.solid(Vector3(1.2, 0.78, 0.85), k.at(-1.9, 3.39, 3.9))
	prop("props/openBook", k.at(-1.9, 3.78, 3.95)); prop("furniture/books", k.at(-2.3, 3.78, 3.8, 30)); coffee_cup(-1.5, 3.78, 3.7)
	prop("furniture/chair", k.at(-1.9, 3, 3.05, 0)); k.solid(Vector3(0.4, 0.5, 0.4), k.at(-1.9, 3.25, 3.05))
	armchair(k.at(-1.5, 3, -2.2, 155)); armchair(k.at(0.1, 3, -2.3, 200)); table(-0.7, -2.5, 3.0)
	armchair(k.at(2.25, 3, 2.75, 80)); prop("tavern/tavern-lantern", k.at(2.5, 3, 3.4, 0, Vector3.ONE * 0.4))
	prop("tavern/tavern-notice-board", k.at(1.9, 3.15, 4.5, 180, Vector3(0.85, 0.85, 0.6)))

func inside_seats() -> Array: return [[-1.75, 2.6, 180], [1.75, 4.05, 0], [2.4, 3.35, 90], [1.05, 1.5, -90], [2.45, 1.55, 90], [-0.35, -2.6, 20]]

# Its front is +z
func bookshelf(w: Transform3D) -> void:
	var dice := RandomNumberGenerator.new()
	dice.seed = int(absf(w.origin.x * 100.0 + w.origin.z * 10.0))
	k.box(Vector3(1.0, 1.85, 0.03), w * k.at(0, 0.925, -0.15), DARK, false, true)
	for x in [-0.485, 0.485]: k.box(Vector3(0.03, 1.85, 0.32), w * k.at(x, 0.925, 0), OAK, false, true)
	for i in 5:
		k.box(Vector3(0.97, 0.035, 0.3), w * k.at(0, 0.08 + i * 0.44, 0), OAK, false, true)
		var x := -0.46
		while i < 4 and x < 0.36:
			var wide := dice.randf_range(0.05, 0.12)
			var high := dice.randf_range(0.24, 0.35)
			k.box(Vector3(wide - 0.006, high, 0.2), w * k.at(x + wide * 0.5, 0.1 + i * 0.44 + high * 0.5, 0.02), [RED, BLUE, Color("3f6b45"), GOLD, Color("6a3a63"), CREAM.darkened(0.2), COPPER][dice.randi() % 7].darkened(0.1), false, true)
			x += wide

func armchair(w: Transform3D) -> void:
	var cloth := RED.darkened(0.25)
	k.box(Vector3(0.68, 0.3, 0.62), w * k.at(0, 0.26, 0), cloth); k.box(Vector3(0.66, 0.75, 0.16), w * k.at(0, 0.72, 0.3, 0, Vector3.ONE, 10), cloth)
	for x in [-0.34, 0.34]: k.box(Vector3(0.12, 0.3, 0.6), w * k.at(x, 0.5, 0.0), cloth.lightened(0.05)); k.box(Vector3(0.07, 0.12, 0.5), w * k.at(x * 0.85, 0.06, 0), DARK)
	k.solid(Vector3(0.75, 0.5, 0.7), w * k.at(0, 0.25, 0))

func board(w: Transform3D, wide: float, high: float) -> void:
	k.box(Vector3(wide, high, 0.04), w, OAK); k.box(Vector3(wide - 0.1, high - 0.1, 0.02), w * k.at(0, 0, 0.018), Color("22282a"))

# Brass and steam: a boiler lying on its stand, two taps, a gauge, an eagle of a valve on top. Its front is +z
func machine(w: Transform3D) -> void:
	k.box(Vector3(0.78, 0.07, 0.46), w * k.at(0, 0.035, 0.0), IRON)
	for x in [-0.33, 0.33]: k.box(Vector3(0.05, 0.3, 0.3), w * k.at(x, 0.2, -0.03), BRASS)
	k.round_(0.19, 0.19, 0.74, w * k.at(0, 0.48, -0.03, 0, Vector3.ONE, 0, 90), COPPER, 12)
	for x in [-0.37, -0.2, 0.2, 0.37]: k.round_(0.2, 0.2, 0.03, w * k.at(x, 0.48, -0.03, 0, Vector3.ONE, 0, 90), BRASS, 12)
	k.round_(0.06, 0.08, 0.14, w * k.at(0, 0.73, -0.03), BRASS, 6); k.ball(0.06, w * k.at(0, 0.84, -0.03), BRASS, 6)
	k.round_(0.07, 0.07, 0.03, w * k.at(0, 0.5, 0.17, 0, Vector3.ONE, 90), CREAM, 8); k.ring(0.06, 0.08, w * k.at(0, 0.5, 0.18, 0, Vector3.ONE, 90), BRASS, 6)
	for x in [-0.22, 0.22]:
		k.round_(0.035, 0.035, 0.13, w * k.at(x, 0.36, 0.17), BRASS, 6); k.round_(0.05, 0.04, 0.04, w * k.at(x, 0.29, 0.17), IRON, 6)
		k.box(Vector3(0.03, 0.03, 0.2), w * k.at(x, 0.3, 0.27), DARK); k.box(Vector3(0.025, 0.16, 0.025), w * k.at(x, 0.48, 0.2, 0, Vector3.ONE, 20), DARK)
		k.round_(0.04, 0.03, 0.06, w * k.at(x, 0.1, 0.17), CREAM, 8)
	k.round_(0.012, 0.012, 0.26, w * k.at(0.42, 0.34, 0.1, 0, Vector3.ONE, 0, 12), BRASS, 6)

func roaster(w: Transform3D) -> void:
	for x in [-0.2, 0.2]: k.box(Vector3(0.05, 0.6, 0.4), w * k.at(x, 0.3, 0), IRON)
	k.round_(0.28, 0.28, 0.5, w * k.at(0, 0.82, 0, 0, Vector3.ONE, 90), IRON.lightened(0.08), 12)
	k.round_(0.24, 0.24, 0.04, w * k.at(0, 0.82, 0.27, 0, Vector3.ONE, 90), BRASS, 12); k.round_(0.07, 0.07, 0.03, w * k.at(0, 0.86, 0.3, 0, Vector3.ONE, 90), DARK, 8)
	k.round_(0.17, 0.05, 0.22, w * k.at(0, 1.2, -0.05), BRASS, 6); k.round_(0.24, 0.24, 0.08, w * k.at(0, 0.44, 0.34), COPPER, 8); k.round_(0.21, 0.21, 0.02, w * k.at(0, 0.48, 0.34), Color("3a2012"), 8)
	k.round_(0.06, 0.06, 1.5, w * k.at(0.0, 1.85, -0.22), IRON, 6)
	k.solid(Vector3(0.6, 1.2, 0.8), w * k.at(0, 0.6, 0.1))

# ---------- the neighbours ----------
func bread_badge(w: Transform3D) -> void:
	for i in 4: k.ring(0.06, 0.1, w * k.at(-0.12 + 0.08 * i, 0.03 * (i % 2), 0, 0, Vector3(1, 1, 1), 90), GOLD, 8)
func key_badge(w: Transform3D) -> void:
	k.ring(0.06, 0.11, w * k.at(0, 0.15, 0, 0, Vector3.ONE, 90), GOLD, 8); k.box(Vector3(0.04, 0.34, 0.03), w * k.at(0, -0.08, 0), GOLD)
	for y in [-0.15, -0.22]: k.box(Vector3(0.1, 0.035, 0.03), w * k.at(0.05, y, 0), GOLD)
func boot_badge(w: Transform3D) -> void:
	k.box(Vector3(0.14, 0.36, 0.03), w * k.at(-0.06, 0.05, 0), GOLD); k.box(Vector3(0.3, 0.12, 0.03), w * k.at(0.02, -0.15, 0), GOLD)

# Low and of rough stone, a long side to the square, with a roof of slate: 8 m by 6
func stone_house() -> void:
	closed = true
	var slate := {"roundtiles": "roundtiles_slate"}
	for x in [-3, -1, 1, 3]:
		if x == -1: wall("Wall_UnevenBrick_Door_Round", x, 0, 3, 0); k.put("DoorFrame_Round_Brick", k.at(x, 0, 3)); k.put("Door_4_Round", k.at(x - 0.51, 0, 2.95))
		else: wall("Wall_UnevenBrick_Window_Wide_Flat", x, 0, 3, 0); window("Wide_Flat1", x, 0, 3, 0, {}, "Wide_Flat_Open" if x != 1 else "")
		wall("Wall_UnevenBrick_Straight", x, 0, -3, 180)
		wall("Wall_Plaster_Window_Wide_Flat" if x in [-3, 1] else "Timbered", x, 3, 3, 0)
		if x in [-3, 1]: window("Wide_Flat1", x, 3, 3, 0); flowers(x, 3.88, 3.22, 0)
		wall("Wall_Plaster_Straight", x, 3, -3, 180)
	for z in [-2, 0, 2]:
		for side in [-1, 1]:
			wall("Wall_UnevenBrick_Window_Thin_Round" if z == 0 else "Wall_UnevenBrick_Straight", side * 4, 0, z, side * 90)
			if z == 0: window("Thin_Round1", side * 4, 0, z, side * 90)
			wall("Timbered", side * 4, 3, z, side * 90)
	corners(4, -3, 3, 0, "Corner_Exterior_Brick"); corners(4, -3, 3, 3, "Corner_Exterior_Wood")
	roof(6, 8, k.at(0, 6, 0, 90), slate)
	for side in [-1, 1]: k.put("Roof_Front_Brick6", k.at(side * 4, 6, 0, side * 90), {}, true)
	k.put("Prop_Chimney2", k.at(-2.4, 8.0, -1.2)); k.put("Prop_Chimney2", k.at(3.1, 8.0, -1.0, 0, Vector3(0.8, 1, 0.8)))
	var before: int = k.faces.size()
	k.solid_roof(4.0, 5.35, 10.85, -4.6, 4.6)
	for i in range(before, k.faces.size()): k.faces[i] = Basis(Vector3.UP, PI / 2) * k.faces[i]
	awning(k.at(2, 2.95, 3.1), 3.6, 1.2, 0.5)
	sign_(k.at(-2.1, 3.0, 3.1), Color("7a2230"), bread_badge)
	vine(1.6, 2.0, -1.0, 5.5, 3.1, 0)
	for x in [-2.4, 0.2]: barrel_pot(x, 3.5)
	k.solid(Vector3(8, 0.1, 6), k.at(0, 0, 0))

# Its upper floor stands out over the street on beams, the gable to the front, moss on the roof: 6 m by 8, 10 above
func timber_house() -> void:
	var moss := {"roundtiles": "roundtiles_moss", "plaster": "plaster_rose"}
	for x in [-2, 0, 2]:
		if x == 2: wall("Wall_UnevenBrick_Door_Flat", x, 0, 4, 0, moss); k.put("DoorFrame_Flat_Brick", k.at(x, 0, 4)); k.put("Door_4_Flat", k.at(x - 0.51, 0, 3.95))
		else: wall("Wall_UnevenBrick_Window_Wide_Round", x, 0, 4, 0, moss); window("Wide_Round1", x, 0, 4, 0)
		k.put("Prop_Support", k.at(x - 0.95, 0.9, 4, 0, Vector3(0.6, 0.68, 0.8)))
		wall("Wall_UnevenBrick_Straight", x, 0, -4, 180, moss)
		wall("Wall_Plaster_Window_Wide_Flat2" if x != 0 else "Wall_Plaster_Window_Wide_Round", x, 3, 5.4, 0, moss)
		window("Wide_Flat1" if x != 0 else "Wide_Round1", x, 3, 5.4, 0, {}, "Wide_Flat_Open" if x != 0 else "")
		wall("Timbered", x, 3, -4, 180, moss)
	for z in [-3, -1, 1, 3]:
		for side in [-1, 1]:
			wall("Wall_UnevenBrick_Straight" if z != 1 else "Wall_UnevenBrick_Window_Thin_Round", side * 3, 0, z, side * 90, moss)
			if z == 1: window("Thin_Round1", side * 3, 0, z, side * 90)
			wall("Timbered" if z in [-3, 3] else "Wall_Plaster_Window_Wide_Flat", side * 3, 3, z, side * 90, moss)
			if z in [-1, 1]: window("Wide_Flat1", side * 3, 3, z, side * 90)
	for side in [-1, 1]:
		k.put("Wall_Plaster_Straight", k.at(side * 3, 3, 4.7, side * 90, Vector3(0.7, 1, 1)), moss); k.solid(Vector3(0.4, 3, 1.4), k.at(side * 2.9, 4.5, 4.7))
	k.boards(Vector3(6.1, 0.22, 1.5), k.at(0, 2.97, 4.7)); k.solid(Vector3(6.1, 0.22, 1.5), k.at(0, 2.97, 4.7))
	corners(3, -4, 4, 0, "Corner_Exterior_Brick"); corners(3, -4, 5.4, 3, "Corner_Exterior_Wood")
	roof(6, 10, k.at(0, 6, 0.7), moss)
	k.put("Roof_Front_Brick6", k.at(0, 6, 5.4), moss, true); k.put("Roof_Front_Brick6", k.at(0, 6, -4, 180), moss, true)
	k.put("Roof_Dormer_RoundTile", k.at(2.55, 6.1, 1.5), moss)
	k.put("Prop_Chimney", k.at(1.4, 7.5, -2.4, 0, Vector3(0.9, 1.15, 0.9)))
	k.solid_roof(4.0, 5.35, 10.85, -4.9, 6.3)
	sign_(k.at(-2.95, 2.55, 4.1), Color("2f4a34"), key_badge)
	vine(0.8, 1.8, -2.9, 2.8, 4.1, 0); vine(1.4, 2.6, 3.1, 5.6, -2, 90)
	k.solid(Vector3(6, 0.1, 8), k.at(0, 0, 0)); barrel_pot(-3.4, 4.5)

# Three storeys, narrow, with a room hung out over the door: 4 m by 6
func tall_house() -> void:
	var slate := {"roundtiles": "roundtiles_slate"}
	for y in [0.0, 3.0, 6.0]:
		var low: bool = y == 0.0
		for x in [-1, 1]:
			if low and x == -1: wall("Wall_UnevenBrick_Door_Round", x, y, 3, 0); k.put("DoorFrame_Round_Brick", k.at(x, 0, 3)); k.put("Door_8_Round", k.at(x - 0.51, 0, 2.95))
			elif low: wall("Wall_UnevenBrick_Window_Wide_Flat", x, y, 3, 0); window("Wide_Flat1", x, y, 3, 0, {}, "Wide_Flat_Open")
			else: wall("Wall_Plaster_Window_Wide_Round", x, y, 3, 0); window("Wide_Round1", x, y, 3, 0, {}, "Wide_Round_Open" if y == 3.0 and x == 1 else "")
			wall("Wall_UnevenBrick_Straight" if low else "Timbered", x, y, -3, 180)
		for z in [-2, 0, 2]:
			for side in [-1, 1]:
				wall("Wall_UnevenBrick_Straight" if low else "Wall_Plaster_Window_Wide_Flat" if z == 0 else "Timbered", side * 2, y, z, side * 90)
				if z == 0 and not low: window("Wide_Flat1", side * 2, y, z, side * 90)
		corners(2, -3, 3, y, "Corner_Exterior_Brick" if low else "Corner_Exterior_Wood")
	roof(4, 6, k.at(0, 9, 0), slate)
	k.put("Roof_Front_Brick4", k.at(0, 9, 3), {}, true); k.put("Roof_Front_Brick4", k.at(0, 9, -3, 180), {}, true)
	k.put("Prop_Chimney2", k.at(-0.9, 10.6, -1.6, 0, Vector3(0.8, 1, 0.8)))
	k.solid_roof(2.75, 8.5, 12.7, -3.7, 3.7)
	balcony(0, 6, 3.05, 0, 3.0, 0.95, "Balcony_Cross_Straight"); flowers(0, 6.95, 4.05, 0, 2.4)
	sign_(k.at(1.9, 3.1, 3.1), Color("6b4a1e"), boot_badge)
	vine(1.4, 2.6, 2.1, 5.6, 1.9, 90); barrel_pot(0.1, 3.5)
	k.solid(Vector3(4, 0.1, 6), k.at(0, 0, 0))
