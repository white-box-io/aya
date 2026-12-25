const timings = {};
for (const label of ["map1", "map2", "map3"]) {
  const start = Date.now();
  const entries = pc.map("Notepad");
  timings[label] = Date.now() - start;
  timings.entries = entries.length;
}
return timings;
