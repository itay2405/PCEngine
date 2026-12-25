function love.conf(t)
	t.console = false
	t.window = nil
	for _, m in ipairs({ "audio", "font", "graphics", "image", "joystick", "keyboard", "mouse", "physics", "sound", "touch", "video", "window" }) do t.modules[m] = false end
end
