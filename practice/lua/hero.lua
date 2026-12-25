-- the practice game: the same on every Lua, so the reader can be compared across them
local made = 0
local hidden = { gems = 5, key = "blue" }

Player = {}
Player.__index = Player

function Player.new(name)
	made = made + 1
	return setmetatable({ name = name, health = 100.5, gold = 250, hits = 0, guarded = false, alive = true, place = { x = 10, y = 20 }, bag = { "sword", "potion" } }, Player)
end

function Player:takeHit(amount, weak)
	if self.guarded then
		return 0
	end
	local real = math.max(1, math.floor(amount * weak))
	self.health = self.health - real
	self.hits = self.hits + 1
	hidden.gems = hidden.gems + 1
	return real
end

function Player:isGuarded()
	return self.guarded
end

function Player:rename(to)
	self.name = to
	return "now " .. to
end

function Player.count()
	return made
end

Boss = setmetatable({}, { __index = Player })
Boss.__index = Boss

function Boss:roar()
	return self.name .. " roars " .. hidden.gems
end

return hidden
