extends Node
# writes the hero down whenever something about it changed, so a test sees what the game itself sees
var was := ""

func _ready() -> void:
	var hero := Hero.new()
	hero.name = "Player"
	add_child(hero)
	var boss := Boss.new()
	boss.name = "Ogre"
	boss.title = "Ogre"
	add_child(boss)
	hero.target = boss
	Game.player = hero

func _process(_delta: float) -> void:
	var h := Game.player
	var now := "%s %s %s %s %s %s" % [h.health, h.gold, h.hits, h.title, h.is_guarded(), h.position.x]
	if now != was:
		was = now
		var f := FileAccess.open(OS.get_executable_path().get_base_dir() + "/said.txt", FileAccess.WRITE)
		f.store_string(now)
		f.close()
