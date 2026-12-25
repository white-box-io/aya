// Read-only Chrome test: maps a Chrome window twice and reports sizes and timings. Clicks nothing.
const chromeTitle = pc.windows().find(title => /Chrome/.test(title));
if (!chromeTitle) return "no Chrome window open";
const timings = [];
let entries = [];
for (let attempt = 0; attempt < 2; attempt++) {
  const started = Date.now();
  entries = pc.map(chromeTitle, 400);
  timings.push(Date.now() - started);
}
const roles = {};
for (const entry of entries) roles[entry.role] = (roles[entry.role] || 0) + 1;
return {
  window: chromeTitle.slice(0, 40),
  timings,
  entries: entries.length,
  roles,
  sample: entries.filter(entry => entry.name).slice(0, 8).map(entry => entry.role + ": " + entry.name.slice(0, 30)),
};
