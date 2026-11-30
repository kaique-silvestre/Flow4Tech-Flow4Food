// Contact sheets for a human/agent check: node sheet.mjs <d|p> [theme] [pairs per sheet]  -> capturas/sheets/*.png (app left, prototype right)
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { chromium, OUT } from "./lib.mjs";
const [res = "d", theme = "light", per = res === "d" ? "4" : "4"] = process.argv.slice(2);
const size = res === "d" ? "1440x900" : "390x844";
const m = JSON.parse(readFileSync(`${OUT}/manifest.json`, "utf8"));
// ONLY="28-,110-" limits the sheet to those ids (written as check-*.png)
const only = process.env.ONLY?.split(",");
const pairs = m.pairs.filter((p) => p.resolution === size && p.theme === theme && (!only || only.some((o) => p.screen.startsWith(o))));
mkdirSync(`${OUT}/sheets`, { recursive: true });
const browser = await chromium.launch();
const [w, h] = res === "d" ? [576, 360] : [234, 506];
const cols = res === "d" ? 1 : 2;
const page = await browser.newPage({ viewport: { width: cols * (2 * w + 24), height: 400 } });
for (let i = 0, n = 0; i < pairs.length; i += Number(per), n++) {
  const cells = pairs.slice(i, i + Number(per)).map((p) => `<figure><figcaption>${p.screen}</figcaption><div>${[p.appImage, p.protoImage].map((f) => f ? `<img src="file://${f}">` : `<i>sem par</i>`).join("")}</div></figure>`).join("");
  const html = `${OUT}/sheets/${only ? "check-" : ""}${res}-${theme}-${n}.html`;
  writeFileSync(html, `<meta charset=utf8><style>body{margin:0;background:#c0c;font:600 12px sans-serif;display:grid;grid-template-columns:repeat(${cols},${2 * w + 24}px)}figure{margin:0;padding:4px 8px}figcaption{color:#fff;padding:2px}div{display:flex;gap:8px}img,i{width:${w}px;height:${h}px;object-fit:contain;background:#fff;display:block}</style>${cells}`);
  await page.goto(`file://${html}`);
  await page.waitForLoadState("load");
  await page.screenshot({ path: html.replace(".html", ".png"), fullPage: true });
}
await browser.close();
console.log(pairs.length, "pairs ->", Math.ceil(pairs.length / Number(per)), "sheets");
