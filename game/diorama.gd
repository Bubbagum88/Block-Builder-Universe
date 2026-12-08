extends Node3D
## The floating block island. For the baseline it is a made-up test terrain
## (hills, sand, water, stone, a few trees) built from noise; reading real
## Minecraft region files replaces this later.
##
## One unit of this node is one block; the node's scale sets how big a block
## looks. Its origin is the centre of the island's bottom.

const SIZE_X := 64
const SIZE_Y := 32
const SIZE_Z := 64
const SEA_LEVEL := 10

enum { AIR, GRASS, DIRT, STONE, SAND, WATER, LOG, LEAVES }

## Flat colours until textures come in.
const COLORS := {
	GRASS: Color(0.36, 0.62, 0.25),
	DIRT: Color(0.52, 0.37, 0.24),
	STONE: Color(0.50, 0.50, 0.50),
	SAND: Color(0.86, 0.80, 0.55),
	WATER: Color(0.20, 0.38, 0.80),
	LOG: Color(0.40, 0.30, 0.18),
	LEAVES: Color(0.20, 0.48, 0.18),
}

## Face directions with the light each face gets, baked into the colour so
## the blocks read clearly without a lit material (top brightest).
const FACES := [
	[Vector3i(0, 1, 0), 1.0],
	[Vector3i(0, -1, 0), 0.5],
	[Vector3i(1, 0, 0), 0.8],
	[Vector3i(-1, 0, 0), 0.8],
	[Vector3i(0, 0, 1), 0.65],
	[Vector3i(0, 0, -1), 0.65],
]

var blocks := PackedByteArray()


func _ready() -> void:
	var t := Time.get_ticks_msec()
	_generate()
	var mesh := _build_mesh()
	var inst := MeshInstance3D.new()
	inst.mesh = mesh
	var mat := StandardMaterial3D.new()
	mat.vertex_color_use_as_albedo = true
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	inst.material_override = mat
	inst.position = Vector3(-SIZE_X / 2.0, 0.0, -SIZE_Z / 2.0)
	add_child(inst)
	print("Block Builder: diorama %dx%dx%d built in %d ms, %d faces" % [
		SIZE_X, SIZE_Y, SIZE_Z, Time.get_ticks_msec() - t,
		mesh.surface_get_array_len(0) / 4 if mesh.get_surface_count() > 0 else 0])


func _index(x: int, y: int, z: int) -> int:
	return (y * SIZE_Z + z) * SIZE_X + x


func get_block(x: int, y: int, z: int) -> int:
	if x < 0 or y < 0 or z < 0 or x >= SIZE_X or y >= SIZE_Y or z >= SIZE_Z:
		return AIR
	return blocks[_index(x, y, z)]


func set_block(x: int, y: int, z: int, b: int) -> void:
	if x < 0 or y < 0 or z < 0 or x >= SIZE_X or y >= SIZE_Y or z >= SIZE_Z:
		return
	blocks[_index(x, y, z)] = b


func _generate() -> void:
	blocks.resize(SIZE_X * SIZE_Y * SIZE_Z)
	blocks.fill(AIR)
	var noise := FastNoiseLite.new()
	noise.seed = 1
	noise.frequency = 0.035
	var rng := RandomNumberGenerator.new()
	rng.seed = 1
	for x in SIZE_X:
		for z in SIZE_Z:
			var h := int(SEA_LEVEL + 2 + noise.get_noise_2d(x, z) * 9.0)
			h = clampi(h, 2, SIZE_Y - 8)
			for y in h:
				var b := STONE
				if y == h - 1:
					b = SAND if h <= SEA_LEVEL + 1 else GRASS
				elif y >= h - 4:
					b = SAND if h <= SEA_LEVEL + 1 else DIRT
				set_block(x, y, z, b)
			for y in range(h, SEA_LEVEL):
				set_block(x, y, z, WATER)
			if h > SEA_LEVEL + 1 and x > 2 and z > 2 and x < SIZE_X - 3 and z < SIZE_Z - 3 \
					and rng.randf() < 0.012:
				_tree(x, h, z)


func _tree(x: int, y: int, z: int) -> void:
	for dy in range(2, 6):
		for dx in range(-2, 3):
			for dz in range(-2, 3):
				if abs(dx) + abs(dz) <= (3 if dy < 4 else 1):
					set_block(x + dx, y + dy, z + dz, LEAVES)
	for dy in 5:
		set_block(x, y + dy, z, LOG)


## One quad per block face that touches air (water also shows against air
## only). Faces at the island's edge count as touching air.
func _build_mesh() -> ArrayMesh:
	var verts := PackedVector3Array()
	var colors := PackedColorArray()
	var indices := PackedInt32Array()
	for y in SIZE_Y:
		for z in SIZE_Z:
			for x in SIZE_X:
				var b := blocks[_index(x, y, z)]
				if b == AIR:
					continue
				for face in FACES:
					var d: Vector3i = face[0]
					var n := get_block(x + d.x, y + d.y, z + d.z)
					if n != AIR and not (n == WATER and b != WATER):
						continue
					var base := verts.size()
					for c in _quad(d):
						verts.append(Vector3(x, y, z) + c)
						colors.append(COLORS[b] * face[1])
					indices.append_array([base, base + 1, base + 2, base, base + 2, base + 3])
	var mesh := ArrayMesh.new()
	if verts.is_empty():
		return mesh
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = verts
	arrays[Mesh.ARRAY_COLOR] = colors
	arrays[Mesh.ARRAY_INDEX] = indices
	mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
	return mesh


## The four corners of a unit cube's face, wound clockwise seen from outside
## (Godot's front faces).
func _quad(d: Vector3i) -> Array:
	match d:
		Vector3i(0, 1, 0):
			return [Vector3(0, 1, 0), Vector3(1, 1, 0), Vector3(1, 1, 1), Vector3(0, 1, 1)]
		Vector3i(0, -1, 0):
			return [Vector3(0, 0, 0), Vector3(0, 0, 1), Vector3(1, 0, 1), Vector3(1, 0, 0)]
		Vector3i(1, 0, 0):
			return [Vector3(1, 0, 0), Vector3(1, 0, 1), Vector3(1, 1, 1), Vector3(1, 1, 0)]
		Vector3i(-1, 0, 0):
			return [Vector3(0, 0, 0), Vector3(0, 1, 0), Vector3(0, 1, 1), Vector3(0, 0, 1)]
		Vector3i(0, 0, 1):
			return [Vector3(0, 0, 1), Vector3(0, 1, 1), Vector3(1, 1, 1), Vector3(1, 0, 1)]
		_:
			return [Vector3(0, 0, 0), Vector3(1, 0, 0), Vector3(1, 1, 0), Vector3(0, 1, 0)]
