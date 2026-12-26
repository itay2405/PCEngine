extends Node
# what the whole game shares: PCEngine should find it as a place to start
var score := 7
var player: Hero
var paused := false
var stats := {"hp": 321, "max_hp": 400, &"coins": 1234, "speed": 1.5, "alive": true, "name": "Ann", "home": Vector2(3, 4), 7: 70}
var team := [{"name": "Bo", "hp": 654.0}, {"name": "Cy", "hp": 88.0, "bag": [5, 6, 777]}]
var waves: Array[int] = [11, 22, 33]
var nothing := []
var marks := PackedInt32Array([4, 5, 6])
