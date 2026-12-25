-- LÖVE without a window
io.stdout:setvbuf("no")
require("game")
function love.update() update() end
