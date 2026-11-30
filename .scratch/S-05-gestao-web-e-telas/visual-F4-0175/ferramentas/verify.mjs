// Integrity check of manifest.json: every referenced image exists with the expected pixel size; every app route and FLOW_SCREENS entry is accounted for.
import { existsSync, readFileSync, readdirSync } from "node:fs";
import { OUT, REPO } from "./lib.mjs";
const m = JSON.parse(readFileSync(`${OUT}/manifest.json`, "utf8"));
const bad = []; const used = new Set();
for (const p of m.pairs) for (const k of ["appImage", "protoImage"]) {
  const f = p[k]; if (!f) continue; used.add(f);
  if (!existsSync(f)) { bad.push(`missing ${f}`); continue; }
  const b = readFileSync(f); const s = `${b.readUInt32BE(16)}x${b.readUInt32BE(20)}`;
  if (s !== p.resolution) bad.push(`${f} is ${s}`);
}
const router = readFileSync(`${REPO}frontend/app/src/router.tsx`, "utf8");
const routes = [...router.matchAll(/path: "([^"]+)"/g)].map((x) => x[1]);
for (const r of routes) {
  const re = new RegExp("^" + r.replace(/\$[a-zA-Z]+/, "[^/?]+") + "(\\?.*)?$");
  if (r !== "/" && !m.pairs.some((p) => re.test(p.appPath))) bad.push(`route never captured: ${r}`);
}
const orphan = ["app", "proto"].flatMap((d) => readdirSync(`${OUT}/${d}`).map((f) => `${OUT}/${d}/${f}`)).filter((f) => !used.has(f) && !f.endsWith("-full.png"));
console.log(JSON.stringify({ pairs: m.pairs.length, both: m.pairs.filter((p) => p.appImage && p.protoImage).length, appOnly: m.pairs.filter((p) => p.appImage && !p.protoImage).length, protoOnly: m.pairs.filter((p) => !p.appImage && p.protoImage).length, byRes: Object.fromEntries(["1440x900", "390x844"].map((r) => [r, m.pairs.filter((p) => p.resolution === r).length])), dark: m.pairs.filter((p) => p.theme === "dark").length, overflow: m.pairs.filter((p) => p.appHorizontalOverflowPx > 0).map((p) => `${p.screen} ${p.resolution} ${p.appHorizontalOverflowPx}`), routes, noRoute: m.prototypeScreensWithoutAppRoute.map((s) => s.id), bad, orphan }, null, 1));
