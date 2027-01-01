extends Node3D
## Puts every station in stations/ into a flat height map with holes, rides down, walks a real physics body into every room, and leaves by
## the ladder with the power off. In a sunken station it starts beside the boat and goes back there, and to the diver's lock, and then down the stair outside. It reads only the exported files, so it also shows how a game can use them.
##   badfacility make 3 godot/stations
##   godot --path godot --headless --import   and then   godot --path godot --headless --fixed-fps 60 [-- name]
##   With pictures, in a window:              godot --path godot --fixed-fps 60 -- --pictures [name]

const SPEED := 3.5
const NONE := 4095 # no room, or no way
const WAYS: Array[Vector2i] = [Vector2i(1, 0), Vector2i(0, 1), Vector2i(-1, 0), Vector2i(0, -1)]

var failures := 0
var stage: Node3D
var model: Node3D
var data: Dictionary
var person: CharacterBody3D
var capsule: CapsuleShape3D
var levels: Array[Dictionary] = []
var links: Array[Dictionary] = []
## Which stop the car stands at, counted from the top.
var lift_stop := 0
var walked := 0.0

func _ready() -> void:
	var words := Array(OS.get_cmdline_user_args())
	var names := words.filter(func(w: String) -> bool: return not w.begins_with("--"))
	var count := 0
	for file in DirAccess.get_files_at("res://stations"):
		if not file.ends_with(".facility.json"): continue
		var id := file.trim_suffix(".facility.json")
		if names.size() > 0 and not id in names: continue
		count += 1
		_build(id)
		for i in 3: await get_tree().physics_frame
		if "--pictures" in words: await _pictures(id)
		else: await _tour(id)
		stage.queue_free()
		await get_tree().process_frame
	_expect(count > 0, "there is nothing in stations/")
	print("%d stations. RESULT %s, %d problems" % [count, "ok" if failures == 0 else "FAILED", failures])
	get_tree().quit(0 if failures == 0 else 1)

func _expect(ok: bool, text: String) -> bool:
	if not ok:
		failures += 1
		print("  PROBLEM ", text)
	return ok

func _vector(a: Array) -> Vector3: return Vector3(a[0], a[1], a[2])

# ---------------------------------------------------------------- the station in a world

func _build(id: String) -> void:
	data = JSON.parse_string(FileAccess.get_file_as_string("res://stations/%s.facility.json" % id))
	var manifest: Dictionary = JSON.parse_string(FileAccess.get_file_as_string("res://stations/%s.noor.json" % id))
	stage = Node3D.new()
	add_child(stage)
	model = load("res://stations/%s.glb" % id).instantiate()
	stage.add_child(model)
	for l: Dictionary in manifest.lods:
		var m: Node3D = model if l.level == 0 else load("res://stations/%s.lod%d.glb" % [id, l.level]).instantiate()
		var triangles := 0
		for n: MeshInstance3D in m.find_children("*", "MeshInstance3D", true, false): triangles += n.mesh.get_faces().size() / 3
		_expect(triangles == int(l.triangles), "%s level %d has %d triangles, the manifest says %d" % [id, l.level, triangles, l.triangles])
		if l.level > 0: m.free()
	for o: Dictionary in data.rooms: _expect(model.find_child(o.node, true, false) != null, "%s has no node %s" % [id, o.node])
	var markers := {}
	for n: Node in model.find_children("*", "", true, false):
		var extras: Variant = n.get_meta("extras") if n.has_meta("extras") else null
		if extras is Dictionary and extras.has("noor") and extras.noor.has("marker"): markers[extras.noor.marker] = markers.get(extras.noor.marker, 0) + 1
		if extras is Dictionary and extras.has("moves") and extras.moves.works != "lift_a": _open(n, extras.moves)
	for k: String in manifest.markers: _expect(markers.get(k, 0) == int(manifest.markers[k]), "%s has %d markers %s, the manifest says %d" % [id, markers.get(k, 0), k, manifest.markers[k]])
	var emergency: int = data.lamps.filter(func(l: Dictionary) -> bool: return l.state == "emergency").size()
	_expect(model.find_children("*", "OmniLight3D", true, false).size() == emergency, id + " lost lamps")
	var bodies := model.find_children("*", "StaticBody3D", true, false).size()
	_expect(bodies > data.rooms.size(), "%s has only %d static bodies" % [id, bodies])
	lift_stop = 0

	# Something solid where a game puts props.
	for p: Dictionary in data.places:
		var box := BoxShape3D.new()
		box.size = _vector(p.prop.size)
		var at := Transform3D(Basis.looking_at(-_vector(p.way)), _vector(p.at) + Vector3.UP * box.size.y / 2)
		_solid(box, at)
	if _sunken(): _solid(WorldBoundaryShape3D.new(), Transform3D.IDENTITY) # a flat sea bed
	else: _height_map(id)
	_read_map(id)

	person = CharacterBody3D.new()
	capsule = CapsuleShape3D.new()
	capsule.radius = 0.35
	capsule.height = 1.86
	var holder := CollisionShape3D.new()
	holder.shape = capsule
	person.add_child(holder)
	person.floor_max_angle = deg_to_rad(50)
	person.floor_snap_length = 0.3
	stage.add_child(person)

func _sunken() -> bool: return data.get("site", "") == "sunken"

## All doors stand open, as in the walking map. In a sunken station the hatches to the sea stay shut, and broken doors stay as they are.
func _open(leaf: Node3D, moves: Dictionary) -> void:
	if _sunken():
		for w: Dictionary in data.ways:
			if w.id == moves.works and (w.state == "broken" or null in w.between): return
	var left: float = moves.max - moves.rest
	if moves.get("kind", "") == "turn": leaf.rotate(_vector(moves.axis), left)
	else: leaf.position += _vector(moves.axis) * left

func _solid(shape: Shape3D, at: Transform3D) -> void:
	var holder := CollisionShape3D.new()
	holder.shape = shape
	var body := StaticBody3D.new()
	body.add_child(holder)
	body.transform = at
	stage.add_child(body)

## The ground of a game as a height map: points 1 m apart, and no ground around a point that is not a number.
func _height_map(id: String) -> void:
	const N := 201
	var shape := HeightMapShape3D.new()
	shape.map_width = N
	shape.map_depth = N
	var heights := PackedFloat32Array()
	heights.resize(N * N)
	var out := 0
	for j in N: for i in N:
		var p := Vector2(i - N / 2, j - N / 2)
		for h: Dictionary in data.ground.holes:
			# A point is left out if it lies in the hole. Its squares go with it, which is what the slack is for.
			if p.x > h.outline[0][0] and p.x < h.outline[2][0] and p.y > h.outline[0][1] and p.y < h.outline[2][1]:
				heights[j * N + i] = NAN
				out += 1
	_expect(out >= data.ground.holes.size(), id + ": a hole is so small that no point of the ground lies in it")
	shape.map_data = heights
	_solid(shape, Transform3D.IDENTITY)

# ---------------------------------------------------------------- the walking map, see docs/format.md

func _read_map(id: String) -> void:
	levels.clear()
	links.clear()
	var f := FileAccess.open("res://stations/%s.walk.bin" % id, FileAccess.READ)
	_expect(f.get_buffer(4).get_string_from_ascii() == "BFWM" and f.get_32() == 2, id + ": the walking map has another format")
	_expect(f.get_float() == 0.5, id + ": the squares have another size")
	var many := f.get_32()
	var climbs := f.get_32()
	for i in many:
		f.get_float()
		f.get_float()
		levels.append({"x": _signed(f), "z": _signed(f), "nx": f.get_32(), "nz": f.get_32()})
	for l in levels: l.squares = f.get_buffer(l.nx * l.nz * 8)
	var ladders: Array = data.ways.filter(func(w: Dictionary) -> bool: return w.kind == "lift" or w.kind == "ladder")
	for i in climbs:
		var way: Dictionary = ladders[f.get_32()]
		f.get_32()
		links.append({"way": way, "bottom": Vector3i(f.get_32(), _signed(f), _signed(f)), "top": Vector3i(f.get_32(), _signed(f), _signed(f))})
		f.get_float()
		f.get_float()

func _signed(f: FileAccess) -> int:
	var v := f.get_32()
	return v - 0x100000000 if v >= 0x80000000 else v

## Where the eight bytes of a square begin, or -1. A spot is (level, x, z).
func _square(s: Vector3i) -> int:
	var l := levels[s.x]
	if s.y < l.x or s.z < l.z or s.y >= l.x + l.nx or s.z >= l.z + l.nz: return -1
	var at: int = ((s.z - l.z) * l.nx + s.y - l.x) * 8
	return -1 if l.squares.decode_s16(at) == -32768 else at

func _byte(s: Vector3i, i: int) -> int: return levels[s.x].squares[_square(s) + i]
## The number of the room and of the way, twelve bits each. The upper four are in the last byte.
func _room(s: Vector3i) -> int: return _byte(s, 2) | (_byte(s, 7) & 15) << 8
func _way(s: Vector3i) -> int: return _byte(s, 3) | (_byte(s, 7) >> 4) << 8
func _point(s: Vector3i) -> Vector3: return Vector3(s.y * 0.5, levels[s.x].squares.decode_s16(_square(s)) / 100.0, s.z * 0.5)

func _beside(s: Vector3i, way: int) -> Vector3i:
	var best := Vector3i(-1, 0, 0)
	var near := 0.62
	var y := _point(s).y
	for l in levels.size():
		var to := Vector3i(l, s.y + WAYS[way].x, s.z + WAYS[way].y)
		if _square(to) >= 0 and absf(_point(to).y - y) < near:
			near = absf(_point(to).y - y)
			best = to
	return best

func _nearest(p: Vector3) -> Vector3i:
	var best := Vector3i(-1, 0, 0)
	var near := 1.5
	for l in levels.size(): for i in range(-2, 3): for j in range(-2, 3):
		var s := Vector3i(l, roundi(p.x * 2) + i, roundi(p.z * 2) + j)
		if _square(s) >= 0 and _point(s).distance_to(p) < near:
			near = _point(s).distance_to(p)
			best = s
	return best

## The way to the nearest square that suits, as a list of [spot, link or null].
func _path(from: Vector3i, goal: Callable, power: bool) -> Array:
	var came := {from: null}
	var queue: Array[Vector3i] = [from]
	var next := 0
	while next < queue.size():
		var at := queue[next]
		next += 1
		if goal.call(at):
			var path := []
			while came[at] != null:
				path.push_front([at, came[at][1]])
				at = came[at][0]
			return path if path.size() > 0 else [[at, null]]
		var open := _byte(at, 6)
		for way in 4:
			if not open & 1 << way: continue
			var to := _beside(at, way)
			if to.x < 0 or came.has(to): continue
			var door := _way(to)
			if not power and door != NONE and door != _way(at):
				var w: Dictionary = data.ways[door]
				if w.has("circuit") and w.kind != "landing" and w.get("opensByHandFrom", "") != (data.rooms[_room(at)].id if _room(at) != NONE else ""): continue
			came[to] = [at, null]
			queue.append(to)
		for l in links:
			if l.way.kind == "lift" and not power: continue
			var to: Vector3i = l.top if l.bottom == at else l.bottom if l.top == at else Vector3i(-1, 0, 0)
			if to.x >= 0 and not came.has(to):
				came[to] = [at, l]
				queue.append(to)
	return []

# ---------------------------------------------------------------- the walk

func _tour(id: String) -> void:
	walked = 0
	var start: Node3D = model.find_child("Marker_SpawnPlayer_start", true, false)
	_place(start.global_position)
	for i in 30: await _step(Vector3.ZERO)
	if not _expect(person.is_on_floor() and absf(_feet().y - start.global_position.y) < 0.1, "%s: the ground does not hold at the start, feet at %s" % [id, _feet()]): return
	var todo := {}
	for o: Dictionary in data.rooms: if o.kind != "shaft": todo[int(o.index)] = o.id
	var all := todo.size()
	while todo.size() > 0:
		var wanted := func(s: Vector3i) -> bool: return todo.has(_room(s)) and _way(s) == NONE
		if not await _go(id, wanted, true, todo): return
	# From the prize out again, with the power gone.
	var prize: int = data.rooms.filter(func(o: Dictionary) -> bool: return "prize" in o.roles)[0].index
	if not await _go(id, func(s: Vector3i) -> bool: return _room(s) == prize and _way(s) == NONE, true, {}): return
	if _sunken():
		var berth := start.global_position
		var lock: String = data.airlocks.filter(func(a: Dictionary) -> bool: return a.id == "airlock_escape")[0].room
		var escape: int = data.rooms.filter(func(o: Dictionary) -> bool: return o.id == lock)[0].index
		if not await _go(id, func(s: Vector3i) -> bool: return _point(s).distance_to(berth) < 0.6, false, {}): return
		if not await _go(id, func(s: Vector3i) -> bool: return _room(s) == escape and _way(s) == NONE, false, {}): return
		print("  %s: walked %d m into all %d rooms, back to the boat and to the diver's lock without power" % [id, walked, all])
		await _outside(id)
		return
	var hut: Dictionary = data.ways.filter(func(w: Dictionary) -> bool: return w.kind == "entrance" and "ladder_hut" in w.between)[0]
	var outside := _vector(hut.at) + _vector(hut.facing) * 2
	if not await _go(id, func(s: Vector3i) -> bool: return Vector2(_point(s).x - outside.x, _point(s).z - outside.z).length() < 0.6 and s.x == 0, false, {}): return
	print("  %s: walked %d m into all %d rooms, and out by the ladder without power" % [id, walked, all])

## The concrete of a sunken station seen from the sea: every building stops a ray from all sides, the boat's way is free, and the stair holds.
func _outside(id: String) -> void:
	var space := get_world_3d().direct_space_state
	for h: Dictionary in data.outside.hulls: _expect(model.find_child(h.node, true, false) != null, "%s has no node %s" % [id, h.node])
	for o: Dictionary in data.rooms:
		var middle := (_vector(o.min) + _vector(o.max)) / 2
		for i in 8:
			var from := middle + Vector3.RIGHT.rotated(Vector3.UP, i * TAU / 8) * 300 + Vector3.UP * 40
			_expect(not space.intersect_ray(PhysicsRayQueryParameters3D.create(from, middle)).is_empty(), "%s: one looks from the sea into %s" % [id, o.id])
	var lane: Array = data.outside.lane
	var boat := BoxShape3D.new()
	var low: float = data.dock.boat.at[1] - data.dock.boat.size[1] / 2
	boat.size = Vector3(absf(lane[2][0] - lane[0][0]) - 0.1, 1.0, absf(lane[2][1] - lane[0][1]) - 0.1)
	var query := PhysicsShapeQueryParameters3D.new()
	query.shape = boat
	query.transform.origin = Vector3((lane[0][0] + lane[2][0]) / 2, low + 0.6, (lane[0][1] + lane[2][1]) / 2)
	var hits := space.intersect_shape(query).map(func(h: Dictionary) -> String: return h.collider.get_parent().name)
	hits.erase("room_" + data.dock.room) # the frame of a docking collar reaches out to the boat
	_expect(hits.is_empty(), "%s: in the way of the boat stands %s" % [id, hits])
	if data.outside.stairs == null: return
	_place(_vector(data.outside.stairs[0]) + (_vector(data.outside.stairs[0]) - _vector(data.outside.stairs[1])).normalized() * Vector3(0.6, 0, 0.6))
	for p: Array in data.outside.stairs:
		var arrived := false
		for i in 600:
			var d := (_vector(p) - _feet()) * Vector3(1, 0, 1)
			arrived = d.length() < 0.15 and absf(_feet().y - p[1]) < 0.4
			if arrived: break
			await _step(d.normalized() * minf(1, d.length() * 8))
		if not _expect(arrived, "%s: stuck on the stair outside at %s on the way to %s" % [id, _feet(), p]): return
	print("  %s: closed from outside, and a diver walked down the stair to the sea bed" % id)

func _feet() -> Vector3: return person.global_position - Vector3.UP * capsule.height / 2
func _place(feet: Vector3) -> void: person.global_position = feet + Vector3.UP * (capsule.height / 2 + 0.03)

func _crouch(low: bool) -> void:
	var height := 1.2 if low else 1.86
	if capsule.height == height: return
	var feet := _feet()
	capsule.height = height
	person.global_position = feet + Vector3.UP * height / 2

func _step(way: Vector3) -> void:
	var was := person.global_position
	person.velocity = Vector3(way.x * SPEED, 0.0 if person.is_on_floor() else person.velocity.y - 0.3, way.z * SPEED)
	person.move_and_slide()
	walked += was.distance_to(person.global_position)
	await get_tree().physics_frame

func _go(id: String, goal: Callable, power: bool, todo: Dictionary) -> bool:
	var at := _nearest(_feet())
	if not _expect(at.x >= 0, "%s: %s is not on the walking map" % [id, _feet()]): return false
	var path := _path(at, goal, power)
	if not _expect(path.size() > 0, "%s: no way from %s to %s" % [id, _feet(), todo.values()]): return false
	for leg: Array in path:
		var to: Vector3i = leg[0]
		var p := _point(to)
		if leg[1] == null:
			_lift_for(to)
			_crouch((_byte(to, 6) | _byte(at, 6)) & 16)
			var arrived := false
			for i in 150:
				var d := Vector3(p.x - _feet().x, 0, p.z - _feet().z)
				if d.length() < 0.12 and absf(_feet().y - p.y) < 0.4:
					arrived = true
					break
				await _step(d.normalized() * minf(1, d.length() * 8))
			if not _expect(arrived, "%s: stuck at %s on the way to %s" % [id, _feet(), p]): return false
		elif leg[1].way.kind == "lift": await _ride(p.y)
		elif not await _climb(id, leg[1].way, to == leg[1].top): return false
		if _room(to) != NONE: todo.erase(_room(to))
		at = to
	return true

func _car() -> Node3D: return model.find_child("lift_a_car", true, false)

## Calls the car, if it is somewhere else.
func _lift_for(to: Vector3i) -> void:
	var door := _way(to)
	if door == NONE or data.ways[door].kind != "landing": return
	var stop := _stop(_point(to).y)
	_car().position.y += _stops()[stop] - _stops()[lift_stop]
	lift_stop = stop

func _stops() -> Array: return data.ways.filter(func(w: Dictionary) -> bool: return w.kind == "lift")[0].stops

## The number of the stop nearest to a height.
func _stop(height: float) -> int:
	var best := 0
	for i in _stops().size(): if absf(_stops()[i] - height) < absf(_stops()[best] - height): best = i
	return best

func _ride(height: float) -> void:
	var stop := _stop(height)
	var left: float = _stops()[stop] - _stops()[lift_stop]
	while left != 0:
		var by := clampf(left, -2.0 / 60, 2.0 / 60)
		_car().position.y += by
		person.global_position.y += by
		left -= by
		await get_tree().physics_frame
	lift_stop = stop
	for i in 5: await _step(Vector3.ZERO)

## Hangs half a metre in front of the ladder and moves along it. The body has to find free space all the way.
func _climb(id: String, way: Dictionary, up: bool) -> bool:
	_crouch(false)
	var facing := _vector(way.facing)
	var bottom := _vector(way.bottom) - facing * 0.5
	var top := Vector3(bottom.x, way.top[1] + 0.05, bottom.z)
	var over := _vector(way.top) + facing * 0.8 + Vector3.UP * 0.05
	var stops: Array[Vector3] = [bottom + Vector3.UP * 0.05, top, over]
	if not up: stops.reverse()
	for goal in stops:
		var hit := person.move_and_collide(goal + Vector3.UP * capsule.height / 2 - person.global_position)
		walked += 4
		if not _expect(hit == null or _feet().distance_to(goal) < 0.12, "%s: %s is blocked at %s on the way to %s" % [id, way.id, _feet(), goal]): return false
		await get_tree().physics_frame
	person.velocity = Vector3.ZERO
	for i in 10: await _step(Vector3.ZERO)
	return true

# ---------------------------------------------------------------- pictures

func _pictures(id: String) -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path("res://shots"))
	var world := WorldEnvironment.new()
	world.environment = Environment.new()
	world.environment.background_mode = Environment.BG_COLOR
	world.environment.tonemap_mode = Environment.TONE_MAPPER_ACES
	world.environment.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	world.environment.ambient_light_color = Color(0.5, 0.55, 0.65)
	world.environment.ambient_light_energy = 0.12
	stage.add_child(world)
	# The lamps that wait for the generator are markers, so the game makes them.
	for n: Node3D in model.find_children("Marker_Light_*", "", true, false):
		var noor: Dictionary = n.get_meta("extras").noor
		if noor.props.state == "broken": continue
		var lamp := OmniLight3D.new()
		lamp.light_color = Color(noor.color[0], noor.color[1], noor.color[2]).linear_to_srgb()
		lamp.light_energy = 3
		lamp.omni_range = noor.props.range
		n.add_child(lamp)
		lamp.position.y = -0.2
	var camera := Camera3D.new()
	camera.fov = 70
	stage.add_child(camera)
	camera.current = true
	for o: Dictionary in data.rooms:
		if not o.job in ["generator_hall", "stairwell"] and not o.roles.any(func(r: String) -> bool: return r in ["prize", "arena", "storage", "landmark"]): continue
		var low := _vector(o.min)
		var high := _vector(o.max)
		camera.look_at_from_position(Vector3(low.x + 1.2, high.y - 1.5 if o.storeys > 1 else low.y + minf(high.y - low.y - 0.5, 3.0), low.z + 1.2), Vector3((low.x + high.x) / 2, low.y + 1, (low.z + high.z) / 2))
		for i in 20: await get_tree().process_frame
		get_viewport().get_texture().get_image().save_png("res://shots/%s_%s.png" % [id, o.id])
