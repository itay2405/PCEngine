class_name Hero extends Node2D
enum Mood { CALM, BRAVE, BEATEN }
const MAX := 100.0
var health := 100.0
var gold := 250
var guarded := false
var mood := 0
var title := "Knight"
var place := Vector2(10, 20)
var bag := ["sword", "potion"]
var target: Node2D
var hits := 0
export var speed := 2.5

func take_hit(amount: int, weak: float) -> int:
	if guarded:
		return 0
	var real := int(max(1, int(amount * weak)))
	health -= real
	hits += 1
	if health <= 0:
		health = 0.0
		mood = Mood.BEATEN
	return real

func heal(by: float) -> void:
	health = min(MAX, health + by)

func is_guarded() -> bool:
	return guarded

func rename(to: String) -> String:
	title = to
	return "now " + title
