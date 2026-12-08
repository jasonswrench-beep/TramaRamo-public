// Real-browser accessibility layout checks for exported StoryCanvas output (accessible HTML player and SCORM runtime).
// Generate output with: dotnet run --project tests/scorm12-runtime/output-generator -c Release -- <fresh folder>
// Then: STORYCANVAS_EXPORT_ROOT=<fresh folder> STORYCANVAS_PLAYWRIGHT_MODULE=<playwright> node tests/html-player/browser-a11y-check.mjs
// Checks, per output: reflow at 1280, 640 (200% zoom) and 320×256 (400% zoom, WCAG 1.4.10) without horizontal scrolling;
// every link/button reachable; no clipped text boxes, also under WCAG 1.4.12 text spacing; forced colors (high contrast);
// reduced motion; a visible focus indicator on every Tab stop. Served through request routing; other requests are aborted.
// A pass is not assistive-technology certification.
import fs from "node:fs";
import path from "node:path";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.STORYCANVAS_PLAYWRIGHT_MODULE || "playwright");
const root = process.env.STORYCANVAS_EXPORT_ROOT;
const outputs = ["player", "scorm-runtime"].filter(name => root && fs.existsSync(path.join(root, name, "index.html")));
if (outputs.length === 0) { console.log(JSON.stringify({ status: "failed-or-blocked", detail: "Set STORYCANVAS_EXPORT_ROOT to a generator output folder." })); process.exit(1); }

const types = { ".html": "text/html; charset=utf-8", ".js": "text/javascript; charset=utf-8", ".css": "text/css; charset=utf-8", ".json": "application/json", ".png": "image/png", ".jpg": "image/jpeg" };
const viewports = [{ name: "1280", width: 1280, height: 800 }, { name: "200%", width: 640, height: 400 }, { name: "400%", width: 320, height: 256 }];
const spacingCss = "*{line-height:1.5!important;letter-spacing:.12em!important;word-spacing:.16em!important}p{margin-bottom:2em!important}";
const failures = []; let assertions = 0; const blocked = [];
function check(value, message) { assertions += 1; if (!value) failures.push(message); }

async function open(browser, output, viewport, media = {}) {
  const context = await browser.newContext({ viewport: { width: viewport.width, height: viewport.height }, ...media });
  const page = await context.newPage();
  const dir = path.resolve(root, output);
  await page.route("**/*", route => {
    const url = new URL(route.request().url());
    if (url.origin !== "http://course.test") { blocked.push(url.href); return route.abort(); }
    const file = path.resolve(dir, decodeURIComponent(url.pathname.slice(1)) || "index.html");
    if (!file.startsWith(dir + path.sep) || !fs.existsSync(file)) return route.fulfill({ status: 404, body: "" });
    return route.fulfill({ status: 200, contentType: types[path.extname(file).toLowerCase()] || "application/octet-stream", body: fs.readFileSync(file) });
  });
  await page.goto("http://course.test/index.html", { waitUntil: "load" });
  return { context, page };
}

// Text boxes whose text does not fit AND is hidden (overflow hidden/clip/scroll on the box or the slide): that is lost content.
// Text that overflows a box with visible overflow stays readable and is not counted.
const clippedText = page => page.evaluate(() => {
  const hides = e => ["hidden", "clip", "scroll", "auto"].some(v => getComputedStyle(e).overflowX === v || getComputedStyle(e).overflowY === v);
  return [...document.querySelectorAll(".object")]
    .filter(o => o.offsetParent !== null && o.querySelector("p"))
    .filter(o => {
      if (hides(o) && (o.scrollHeight > o.clientHeight + 1 || o.scrollWidth > o.clientWidth + 1)) return true;
      const slide = o.closest(".slide"); if (!slide || !hides(slide)) return false;
      const s = slide.getBoundingClientRect(); const r = o.querySelector("p").getBoundingClientRect();
      return r.bottom > s.bottom + 1 || r.right > s.right + 1 || r.top < s.top - 1 || r.left < s.left - 1;
    })
    .map(o => (o.textContent || "").trim().slice(0, 40));
});

async function tabStops(page, limit = 40) {
  const stops = [];
  await page.evaluate(() => { document.activeElement && document.activeElement.blur(); window.scrollTo(0, 0); });
  for (let i = 0; i < limit; i++) {
    await page.keyboard.press("Tab");
    const info = await page.evaluate(() => {
      const e = document.activeElement; if (!e || e === document.body) return null;
      const s = getComputedStyle(e); const r = e.getBoundingClientRect();
      return { key: e.tagName + "|" + (e.id || e.getAttribute("href") || e.textContent.trim().slice(0, 30)),
        outline: s.outlineStyle !== "none" && parseFloat(s.outlineWidth) >= 1, shadow: s.boxShadow !== "none",
        inView: r.width > 0 && r.height > 0 && r.left >= -1 && r.right <= innerWidth + 1 && r.top >= -1 && r.bottom <= innerHeight + 1 };
    });
    if (!info || stops.some(s => s.key === info.key)) break;
    stops.push(info);
  }
  return stops;
}

const browser = await chromium.launch({ headless: true });
const report = {};
try {
  for (const output of outputs) {
    report[output] = {};
    for (const viewport of viewports) {
      const { context, page } = await open(browser, output, viewport);
      const label = `${output} @ ${viewport.name}`;
      const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
      check(overflow <= 1, `${label}: page scrolls horizontally by ${overflow}px`);
      const controls = await page.evaluate(() => [...document.querySelectorAll("a[href], button")].filter(e => !e.classList.contains("skip-link"))
        .map(e => { const r = e.getBoundingClientRect(); return { text: e.textContent.trim().slice(0, 30), ok: r.width > 0 && r.height > 0 && r.left >= -1 && r.right <= innerWidth + 1 }; }));
      for (const c of controls) check(c.ok, `${label}: control "${c.text}" is cut off or outside the viewport`);
      // Navigation entries must not overlap each other (list markers drawn over the previous link did).
      const navOverlap = await page.evaluate(() => {
        const items = [...document.querySelectorAll('nav[aria-label="Slide navigation"] li')].map(li => {
          const range = document.createRange(); range.selectNodeContents(li); return [...range.getClientRects()]; });
        let overlaps = 0;
        for (let i = 0; i < items.length; i++) for (let j = i + 1; j < items.length; j++)
          for (const a of items[i]) for (const b of items[j]) if (a.left < b.right - 1 && b.left < a.right - 1 && a.top < b.bottom - 1 && b.top < a.bottom - 1) overlaps++;
        const marker = [...document.querySelectorAll('nav[aria-label="Slide navigation"] li')].some(li => getComputedStyle(li).listStylePosition === "outside" && getComputedStyle(li.parentElement).display.includes("flex"));
        return overlaps + (marker ? 1 : 0);
      });
      check(navOverlap === 0, `${label}: slide navigation entries overlap (${navOverlap})`);
      const clipped = await clippedText(page);
      check(clipped.length === 0, `${label}: ${clipped.length} text box(es) clipped: ${clipped.join(" | ")}`);
      // Authored run sizes: proportional to the slide on wide screens (canvas px × slide width / canvas width, at least 12px);
      // in the reading column, 1rem per 24 canvas px within 14–40px. Larger authored text stays larger.
      const sizes = await page.evaluate(() => [...document.querySelectorAll(".object .run")].filter(r => r.offsetParent !== null).map(r => {
        const slide = r.closest(".slide"); const fs = parseFloat(r.style.getPropertyValue("--fs")); const canvas = parseFloat(slide.style.getPropertyValue("--canvas-w"));
        return { text: r.textContent.slice(0, 24), fs, actual: parseFloat(getComputedStyle(r).fontSize), slideWidth: slide.getBoundingClientRect().width - 2, canvas, column: getComputedStyle(slide).aspectRatio === "auto" };
      }));
      check(sizes.length >= 2, `${label}: only ${sizes.length} sized text run(s)`);
      for (const s of sizes) {
        const expected = s.column ? Math.min(40, Math.max(14, s.fs * 16 / 24)) : Math.max(12, s.fs * s.slideWidth / s.canvas);
        check(Math.abs(s.actual - expected) <= 1, `${label}: run "${s.text}" is ${s.actual}px, expected ${expected.toFixed(2)}px`);
      }
      const largest = sizes.reduce((a, b) => (b.fs > a.fs ? b : a), sizes[0]); const smallest = sizes.reduce((a, b) => (b.fs < a.fs ? b : a), sizes[0]);
      check(!largest || largest.fs === smallest.fs || largest.actual > smallest.actual, `${label}: larger authored text is not rendered larger`);
      // Authored bullets are real lists whose markers have room inside the text box; subscripts are sub elements.
      const lists = await page.evaluate(() => [...document.querySelectorAll(".object .list")].filter(l => l.offsetParent !== null).map(l => {
        const li = l.querySelector("li");
        return { items: l.querySelectorAll("li").length, pad: parseFloat(getComputedStyle(li).marginLeft) + parseFloat(getComputedStyle(l).paddingLeft), em: parseFloat(getComputedStyle(li).fontSize), left: l.getBoundingClientRect().left };
      }));
      check(lists.length >= 1 && lists.every(l => l.items >= 3), `${label}: authored bullets are not a real list (${JSON.stringify(lists)})`);
      for (const l of lists) check(l.pad >= l.em && l.left >= 0, `${label}: list markers have no room inside the text box`);
      check(await page.evaluate(() => [...document.querySelectorAll(".object sub")].some(e => e.textContent === "2")), `${label}: subscript was not exported as sub`);
      const stops = await tabStops(page);
      check(stops.length >= 3, `${label}: only ${stops.length} Tab stops`);
      for (const s of stops) {
        check(s.outline || s.shadow, `${label}: no visible focus indicator on ${s.key}`);
        check(s.inView, `${label}: focused ${s.key} is not fully on screen`);
      }
      await page.addStyleTag({ content: spacingCss });
      const spaced = await clippedText(page);
      check(spaced.length === 0, `${label}: ${spaced.length} text box(es) clipped under WCAG text spacing: ${spaced.join(" | ")}`);
      report[output][viewport.name] = { overflow, controls: controls.length, clipped: clipped.length, tabStops: stops.length, clippedWithSpacing: spaced.length, runSizes: sizes.map(s => s.actual) };
      await context.close();
    }
    // Forced colors (Windows high contrast) and reduced motion at the default width.
    {
      const { context, page } = await open(browser, output, viewports[0], { forcedColors: "active", reducedMotion: "reduce" });
      const label = `${output} @ forced colors`;
      const opted = await page.evaluate(() => [...document.querySelectorAll("*")].filter(e => getComputedStyle(e).forcedColorAdjust === "none").length);
      check(opted === 0, `${label}: ${opted} element(s) opt out of forced colors`);
      const buttons = await page.evaluate(() => [...document.querySelectorAll("button")].map(b => { const s = getComputedStyle(b); return { text: b.textContent.trim(), border: s.borderStyle !== "none" && parseFloat(s.borderWidth) >= 1 }; }));
      for (const b of buttons) check(b.border, `${label}: button "${b.text}" has no visible border in forced colors`);
      for (const s of await tabStops(page)) check(s.outline || s.shadow, `${label}: no visible focus indicator on ${s.key}`);
      const motion = await page.evaluate(() => ({ scroll: getComputedStyle(document.documentElement).scrollBehavior, animations: document.getAnimations().length }));
      check(motion.scroll === "auto" && motion.animations === 0, `${output} @ reduced motion: scroll-behavior ${motion.scroll}, ${motion.animations} animation(s)`);
      report[output].forcedColors = { optedOut: opted, buttons: buttons.length, scroll: motion.scroll, animations: motion.animations };
      await context.close();
    }
  }
  check(blocked.length === 0, "Requests left the harness origin: " + blocked.join(", "));
  console.log(JSON.stringify({ browser: "Chromium", outputs, assertions, failed: failures.length, status: failures.length ? "failed" : "passed", report, failures }, null, 1));
  if (failures.length) process.exitCode = 1;
} finally { await browser.close(); }
