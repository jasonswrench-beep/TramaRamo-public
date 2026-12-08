// Accessibility-tree checks for exported StoryCanvas output: what a screen reader is given, as Chromium computes it.
// Generate output with: dotnet run --project tests/scorm12-runtime/output-generator -c Release -- <fresh folder>
// Then: STORYCANVAS_EXPORT_ROOT=<fresh folder> STORYCANVAS_PLAYWRIGHT_MODULE=<playwright> node tests/html-player/browser-aria-check.mjs
// Checks, per output (accessible player and SCORM runtime): page language and title; skip link first; banner, navigation
// and main landmarks; one named navigation list entry per slide; each slide a region named by its own level-2 heading,
// which comes first; authored bullets announced as lists with their items; subscript announced; every image named;
// a status message. In the player it also checks that Next moves the status message, aria-current and the visible region.
// This is Chromium's accessibility tree, a proxy for screen readers; it is not NVDA, JAWS or Narrator testing.
import fs from "node:fs";
import path from "node:path";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.STORYCANVAS_PLAYWRIGHT_MODULE || "playwright");
const root = process.env.STORYCANVAS_EXPORT_ROOT;
const outputs = ["player", "scorm-runtime"].filter(name => root && fs.existsSync(path.join(root, name, "index.html")));
if (outputs.length === 0) { console.log(JSON.stringify({ status: "failed-or-blocked", detail: "Set STORYCANVAS_EXPORT_ROOT to a generator output folder." })); process.exit(1); }

const types = { ".html": "text/html; charset=utf-8", ".js": "text/javascript; charset=utf-8", ".css": "text/css; charset=utf-8", ".json": "application/json", ".png": "image/png", ".jpg": "image/jpeg" };
const failures = []; let assertions = 0; const blocked = [];
function check(value, message) { assertions += 1; if (!value) failures.push(message); }

async function open(browser, output) {
  const context = await browser.newContext({ viewport: { width: 1280, height: 800 } });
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

const browser = await chromium.launch({ headless: true });
const report = {};
try {
  for (const output of outputs) {
    const { context, page } = await open(browser, output);
    const label = output;
    const manifest = JSON.parse(fs.readFileSync(path.join(root, output, "manifest.json"), "utf8"));
    const slides = manifest.slides.map(s => s.name);
    const title = manifest.title;
    const isPlayer = await page.locator("#storycanvas-player-next").count() === 1;

    check(await page.evaluate(() => document.documentElement.lang) === "en", `${label}: page language is not declared`);
    check(await page.title() === title, `${label}: page title is not the course title`);
    await page.keyboard.press("Tab");
    check(await page.evaluate(() => document.activeElement.classList.contains("skip-link")), `${label}: the skip link is not the first Tab stop`);

    await expectRole(page, "banner", label, 1);
    await expectRole(page, "navigation", label, 1);
    await expectRole(page, "main", label, 1);
    check(await page.getByRole("heading", { level: 1, name: title, exact: true }).count() === 1, `${label}: the course title is not the one level-1 heading`);
    const nav = page.getByRole("navigation", { name: "Slide navigation" });
    const navLinks = await nav.getByRole("link").allTextContents();
    check(JSON.stringify(navLinks) === JSON.stringify(slides), `${label}: navigation links ${JSON.stringify(navLinks)} do not match slides ${JSON.stringify(slides)}`);
    check(await nav.getByRole("list").count() === 1 && await nav.getByRole("listitem").count() === slides.length, `${label}: navigation is not one list with an item per slide`);

    // Every slide is a region named by its own heading, and the heading is the first thing in it.
    const regions = await page.evaluate(() => [...document.querySelectorAll("section.slide-section")].map(section => {
      const labelled = document.getElementById(section.getAttribute("aria-labelledby") || "");
      const firstContent = section.querySelector("h1,h2,h3,h4,h5,h6,p,li,img,[role=img]");
      return { name: labelled ? labelled.textContent : null, headingLevel: labelled ? labelled.tagName : null, firstIsHeading: firstContent === labelled };
    }));
    check(regions.length === slides.length, `${label}: ${regions.length} slide regions for ${slides.length} slides`);
    regions.forEach((r, i) => {
      check(r.name === slides[i] && r.headingLevel === "H2", `${label}: slide ${i + 1} region is not named by its level-2 heading`);
      check(r.firstIsHeading, `${label}: slide ${i + 1} content comes before its heading`);
    });

    // Content semantics as the accessibility tree exposes them.
    const firstRegion = page.getByRole("region", { name: slides[0], exact: true });
    const snapshot = await firstRegion.ariaSnapshot();
    check(/- list:\n(\s+- listitem:[\s\S]*?){3}/.test(snapshot), `${label}: authored bullets are not announced as a list of items`);
    check(/subscript: "2"/.test(snapshot), `${label}: the subscript is not announced as a subscript`);
    const unnamedImages = await page.evaluate(() => [...document.querySelectorAll("img,[role=img]")].filter(e => !(e.getAttribute("alt") || e.getAttribute("aria-label") || "").trim()).length);
    check(unnamedImages === 0, `${label}: ${unnamedImages} image(s) have no accessible name`);
    const statuses = await page.getByRole("status").allTextContents();
    check(statuses.length === 1 && statuses[0].trim().length > 0, `${label}: expected one nonempty status message, found ${JSON.stringify(statuses)}`);

    let afterNext = null;
    if (isPlayer) {
      check(await nav.getByRole("link", { name: slides[0], exact: true }).getAttribute("aria-current") === "page", `${label}: the first slide link is not marked current`);
      await page.click("#storycanvas-player-next");
      const status = (await page.getByRole("status").textContent()).trim();
      const current = await nav.locator('a[aria-current="page"]').allTextContents();
      const visible = await page.getByRole("region").evaluateAll(list => list.filter(r => !r.closest("[hidden]")).map(r => r.getAttribute("aria-labelledby")));
      afterNext = { status, current, visible };
      check(status === `Slide 2 of ${slides.length}: ${slides[1]}`, `${label}: after Next the status says "${status}"`);
      check(JSON.stringify(current) === JSON.stringify([slides[1]]), `${label}: after Next the current link is ${JSON.stringify(current)}`);
      check(JSON.stringify(visible) === JSON.stringify(["slide-title-2"]), `${label}: after Next the exposed regions are ${JSON.stringify(visible)}`);
      check(await page.evaluate(() => document.activeElement && document.activeElement.id === "slide-title-2"), `${label}: after Next focus is not on the new slide heading`);
    }
    report[output] = { slides: slides.length, navLinks: navLinks.length, regions: regions.length, statuses, afterNext };
    await context.close();
  }
  check(blocked.length === 0, "Requests left the harness origin: " + blocked.join(", "));
  console.log(JSON.stringify({ browser: "Chromium", outputs, assertions, failed: failures.length, status: failures.length ? "failed" : "passed", report, failures }, null, 1));
  if (failures.length) process.exitCode = 1;
} finally { await browser.close(); }

async function expectRole(page, role, label, count) {
  const found = await page.getByRole(role).count();
  check(found === count, `${label}: ${found} ${role} landmark(s), expected ${count}`);
}
