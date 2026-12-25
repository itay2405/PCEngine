// the practice game: classes and globals anyone can reach
class Player {
	constructor(name) {
		this.name = name;
		this.health = 100.5;
		this.gold = 250;
		this.hits = 0;
		this.guarded = false;
		this.alive = true;
		this.place = { x: 10, y: 20 };
		this.bag = ["sword", "potion"];
		this.target = null;
	}
	takeHit(amount, weak) {
		if (this.guarded) return 0;
		const real = Math.max(1, Math.floor(amount * weak));
		this.health -= real;
		this.hits++;
		secret.gems++;
		return real;
	}
	isGuarded() { return this.guarded; }
	rename(to) {
		this.name = to;
		return "now " + to;
	}
	get level() { return this._level || 1; }
	set level(v) { this._level = v; }
	static count() { return 2; }
}
class Boss extends Player {
	roar() { return this.name + " roars " + secret.gems; }
}
let secret = { gems: 5, key: "blue" };
var Game = { score: 7, title: "PCEngine practice", player: new Player("Knight"), boss: new Boss("Ogre"), seen: new Map([["cave", 3]]) };
Game.player.target = Game.boss;
function reward(n) {
	secret.gems += 1000;
	return n * 2;
}
Game.update = function () {
	const p = this.player;
	return [p.health, p.gold, p.hits, p.isGuarded(), p.name, p.place.x, secret.gems, p.level].join(" ");
};
