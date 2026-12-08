extends Node
## Holding the diorama with the grip buttons.
##
## One hand: the diorama follows the hand's position and turns with the
## hand around the vertical axis (it always stays level).
## Two hands: it follows the point between the hands, turns with the line
## between them, and grows or shrinks as the hands move apart or together.
##
## Each frame the hands give an "anchor" (place, heading, size). When a grip
## starts or ends, the diorama's place relative to the anchor is noted, and
## from then on it keeps that place relative to the moving anchor.

## Grip pressed past this counts as holding.
const GRIP_ON := 0.6
## Let go below this (a gap so a half-pressed grip doesn't flicker).
const GRIP_OFF := 0.4
## Size limits, in metres per block: from a small table model to life size.
const MIN_BLOCK_SIZE := 0.004
const MAX_BLOCK_SIZE := 1.0

var target: Node3D
var hands: Array[XRController3D] = []

var _held: Array[bool] = [false, false]
var _start_anchor := Transform3D()
var _start_target := Transform3D()


func _process(_delta: float) -> void:
	if target == null:
		return
	var changed := false
	for i in hands.size():
		var grip := hands[i].get_float("grip")
		var now := grip > (GRIP_OFF if _held[i] else GRIP_ON)
		if now != _held[i]:
			_held[i] = now
			changed = true
			if now:
				hands[i].trigger_haptic_pulse("haptic", 0.0, 0.3, 0.05, 0.0)

	var anchor = _anchor()
	if anchor == null:
		return
	if changed:
		_start_anchor = anchor
		_start_target = target.global_transform
		return
	var t: Transform3D = anchor * _start_anchor.affine_inverse() * _start_target
	var size := t.basis.get_scale().x
	if size < MIN_BLOCK_SIZE or size > MAX_BLOCK_SIZE:
		# Past a limit: keep the move and turn, hold the size at the limit,
		# and start again from here so letting the hands back doesn't jump.
		var clamped := clampf(size, MIN_BLOCK_SIZE, MAX_BLOCK_SIZE)
		t.basis = t.basis.orthonormalized().scaled(Vector3.ONE * clamped)
		target.global_transform = t
		_start_anchor = anchor
		_start_target = t
		return
	target.global_transform = t


## The anchor of the hands now holding, or null when none is.
func _anchor():
	var held: Array[XRController3D] = []
	for i in hands.size():
		if _held[i]:
			held.append(hands[i])
	if held.is_empty():
		return null
	if held.size() == 1:
		var h := held[0].global_transform
		var fwd := -h.basis.z
		var yaw := atan2(-fwd.x, -fwd.z)
		return Transform3D(Basis(Vector3.UP, yaw), h.origin)
	var a := held[0].global_position
	var b := held[1].global_position
	var across := b - a
	var yaw := atan2(-across.z, across.x)
	var dist := maxf(across.length(), 0.01)
	return Transform3D(Basis(Vector3.UP, yaw).scaled(Vector3.ONE * dist), (a + b) * 0.5)
