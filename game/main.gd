extends Node3D
## Builds the scene: the player (headset and two controllers), light, sky,
## and the floating diorama. Without a headset (a PC run of the editor) a
## fixed camera looks at the diorama instead, so the scene can still be seen.

const Diorama := preload("res://diorama.gd")
const Grab := preload("res://grab.gd")

## Where the diorama starts, in metres from the play-space origin: in front
## of the player at about table height.
const DIORAMA_START := Vector3(0.0, 0.8, -0.8)
## The diorama's starting size: metres per block.
const DIORAMA_BLOCK_SIZE := 0.02


func _ready() -> void:
	_add_environment()

	var diorama := Diorama.new()
	diorama.name = "Diorama"
	diorama.position = DIORAMA_START
	diorama.scale = Vector3.ONE * DIORAMA_BLOCK_SIZE
	add_child(diorama)

	var xr := XRServer.find_interface("OpenXR")
	if xr != null and (xr.is_initialized() or xr.initialize()):
		get_viewport().use_xr = true
		# The headset decides the frame rate; no vsync from Godot.
		DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
		_add_player(diorama)
		print("Block Builder: OpenXR running")
	else:
		var cam := Camera3D.new()
		cam.position = Vector3(0.0, 1.5, 0.4)
		add_child(cam)
		cam.look_at(DIORAMA_START + Vector3(0.0, 0.2, 0.0))
		print("Block Builder: no OpenXR, showing the desktop view")


func _add_environment() -> void:
	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color(0.53, 0.72, 0.95)
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color(1, 1, 1)
	env.ambient_light_energy = 0.4
	var world_env := WorldEnvironment.new()
	world_env.environment = env
	add_child(world_env)

	# A floor so the diorama isn't floating in nothing.
	var floor := MeshInstance3D.new()
	var plane := PlaneMesh.new()
	plane.size = Vector2(20, 20)
	floor.mesh = plane
	var floor_mat := StandardMaterial3D.new()
	floor_mat.albedo_color = Color(0.18, 0.20, 0.22)
	floor_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	floor.material_override = floor_mat
	add_child(floor)


func _add_player(diorama: Node3D) -> void:
	var origin := XROrigin3D.new()
	add_child(origin)
	origin.add_child(XRCamera3D.new())

	var hands: Array[XRController3D] = []
	for tracker in ["left_hand", "right_hand"]:
		var hand := XRController3D.new()
		hand.name = tracker
		hand.tracker = tracker
		hand.pose = "grip"
		var model := MeshInstance3D.new()
		var box := BoxMesh.new()
		box.size = Vector3(0.04, 0.04, 0.10)
		model.mesh = box
		hand.add_child(model)
		origin.add_child(hand)
		hands.append(hand)

	var grab := Grab.new()
	grab.name = "Grab"
	grab.target = diorama
	grab.hands = hands
	add_child(grab)
