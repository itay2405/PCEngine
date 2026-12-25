local hidden = require("hero")
G = { score = 7, level = 3, title = "PCEngine practice" }
G.player = Player.new("Knight")
G.boss = setmetatable(Player.new("Ogre"), Boss)
G.player.target = G.boss
G.words = {}
for i = 1, 300 do G.words["word" .. i] = i end

local was
-- called every frame: says so when something about the player changed
function update()
	local p = G.player
	local now = string.format("%g %g %g %s %s %g %g", p.health, p.gold, p.hits, tostring(p:isGuarded()), p.name, p.place.x, hidden.gems)
	if now ~= was then
		was = now
		print(now)
		io.stdout:flush()
	end
end
