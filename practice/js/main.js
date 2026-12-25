// Electron's side of the practice game: one hidden page. What the page says goes into a file the test reads
const { app, BrowserWindow } = require("electron");
const fs = require("fs");
app.on("ready", () => {
	const w = new BrowserWindow({ show: false, width: 640, height: 480, webPreferences: { backgroundThrottling: false } });
	w.on("page-title-updated", (e, title) => fs.writeFileSync(process.env.PCE_STATE, title));
	w.loadFile("index.html");
});
