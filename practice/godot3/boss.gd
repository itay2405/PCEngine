class_name Boss extends Hero
var rage := 3

func is_guarded() -> bool:
	return rage > 5 or .is_guarded()
