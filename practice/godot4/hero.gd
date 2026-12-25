class_name Hero extends Node2D
enum Mood { CALM, BRAVE, BEATEN }
const MAX := 100.0
static var made := 0
var health := 100.0
var gold := 250
var guarded := false
var mood: Mood = Mood.CALM
var title := "Knight"
var place := Vector2(10, 20)
var bag := ["sword", "potion"]
var target: Hero
var hits := 0
@export var speed: float = 2.5

func _init() -> void:
	made += 1

func take_hit(amount: int, weak: float) -> int:
	if guarded:
		return 0
	var real := maxi(1, int(amount * weak))
	health -= real
	hits += 1
	if health <= 0:
		health = 0
		mood = Mood.BEATEN
	return real

func heal(by: float) -> void:
	health = minf(MAX, health + by)

func is_guarded() -> bool:
	return guarded

func rename(to: String) -> String:
	title = to
	return "now " + title
