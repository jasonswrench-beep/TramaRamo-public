import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { createRequire } from "node:module";
import { fileURLToPath, pathToFileURL } from "node:url";

const require = createRequire(import.meta.url);
const modulePath = process.env.STORYCANVAS_PLAYWRIGHT_MODULE || "playwright";
const { chromium } = require(modulePath);
const executablePath = process.env.STORYCANVAS_CHROMIUM || undefined;
const here = path.dirname(fileURLToPath(import.meta.url));
const runtimePath = path.resolve(here, "../../src/TramaRamo.Core/Resources/storycanvas-html-player.js");
const runtime = fs.readFileSync(runtimePath, { encoding: "utf8" });
assert.equal(runtime.charCodeAt(0) === 0xFEFF, false, "runtime gained a UTF-8 BOM");

let assertions = 0;
function check(value, message) { assertions += 1; assert.ok(value, message); }
function documentMarkup({ missingPrevious = false } = {}) {
  const links = [1, 2, 3].map(index => `<li><a href="#slide-${index}">Slide ${index}</a></li>`).join("");
  const sections = [1, 2, 3].map(index => `<section class="slide-section" id="slide-${index}" aria-labelledby="slide-title-${index}"><h2 id="slide-title-${index}">Slide ${index}</h2><p>Content ${index}</p></section>`).join("");
  return `<!doctype html><html lang="en"><head><meta charset="utf-8"><link rel="stylesheet" href="styles.css"><title>Browser check</title></head><body><a class="skip-link" href="#course">Skip to course</a><nav aria-label="Slide navigation"><ol>${links}</ol></nav><main id="course"><div class="storycanvas-player-controls" role="group" aria-label="Course slide controls">${missingPrevious ? "" : '<button type="button" id="storycanvas-player-previous">Previous slide</button>'}<p id="storycanvas-player-position" role="status" aria-live="polite">All course sections are visible until interactive navigation starts.</p><button type="button" id="storycanvas-player-next">Next slide</button></div>${sections}</main><script src="storycanvas-player.js"></script></body></html>`;
}

const root = fs.mkdtempSync(path.join(os.tmpdir(), "StoryCanvas-PlayerBrowser-"));
let browser;
try {
  fs.writeFileSync(path.join(root, "storycanvas-player.js"), runtime, { encoding: "utf8", flag: "wx" });
  fs.writeFileSync(path.join(root, "styles.css"), "a:focus-visible,.storycanvas-player-controls button:focus-visible{outline:3px solid #f59e0b;outline-offset:3px}@media(prefers-reduced-motion:reduce){*{scroll-behavior:auto!important}}", { encoding: "utf8", flag: "wx" });
  fs.writeFileSync(path.join(root, "index.html"), documentMarkup(), { encoding: "utf8", flag: "wx" });
  fs.writeFileSync(path.join(root, "invalid.html"), documentMarkup({ missingPrevious: true }), { encoding: "utf8", flag: "wx" });
  browser = await chromium.launch({ executablePath, headless: true, args: ["--no-sandbox", "--disable-dev-shm-usage"] });
  const context = await browser.newContext({ reducedMotion: "reduce" });
  const page = await context.newPage(); const network = [];
  page.on("request", request => { if (/^https?:/i.test(request.url())) network.push(request.url()); });
  await page.goto(pathToFileURL(path.join(root, "index.html")).href, { waitUntil: "load" });

  check(await page.getByRole("button", { name: "Previous slide" }).count() === 1, "Previous button lost its accessible role/name");
  check(await page.getByRole("button", { name: "Next slide" }).count() === 1, "Next button lost its accessible role/name");
  check(await page.getByRole("status").getAttribute("aria-live") === "polite", "Position status lost polite live semantics");
  check(JSON.stringify(await page.locator(".slide-section").evaluateAll(nodes => nodes.map(node => node.hidden))) === JSON.stringify([false, true, true]), "Initial progressive visibility is not one slide");
  check(await page.locator('nav a[aria-current="page"]').getAttribute("href") === "#slide-1", "Initial navigation current-page state is wrong");
  check(await page.locator("#storycanvas-player-previous").isDisabled(), "Previous was not disabled on the first slide");
  check(!(await page.locator("#storycanvas-player-next").isDisabled()), "Next was disabled on the first slide");
  check((await page.getByRole("status").textContent())?.includes("Slide 1 of 3: Slide 1"), "Initial polite position text is wrong");
  check(network.length === 0, "Player requested an HTTP(S) resource");

  await page.locator("#storycanvas-player-next").focus();
  const focusStyle = await page.locator("#storycanvas-player-next").evaluate(node => ({ style: getComputedStyle(node).outlineStyle, width: getComputedStyle(node).outlineWidth }));
  check(focusStyle.style !== "none" && focusStyle.width !== "0px", "Keyboard control has no visible focus outline");
  await page.keyboard.press("Enter");
  check(await page.evaluate(() => document.activeElement?.id) === "slide-title-2", "Explicit Next did not focus the destination heading");
  check(await page.locator("#slide-title-2").getAttribute("tabindex") === "-1", "Focused destination heading was added to normal tab order");
  check(JSON.stringify(await page.locator(".slide-section").evaluateAll(nodes => nodes.map(node => node.hidden))) === JSON.stringify([true, false, true]), "Next did not show exactly slide 2");
  check(await page.locator('nav a[aria-current="page"]').getAttribute("href") === "#slide-2", "Next did not move current-page state");
  check((await page.getByRole("status").textContent())?.includes("Slide 2 of 3: Slide 2"), "Next did not update polite status");

  await page.getByRole("button", { name: "Next slide" }).click();
  check(await page.evaluate(() => document.activeElement?.id) === "slide-title-3", "Second Next did not focus slide 3 heading");
  check(await page.locator("#storycanvas-player-next").isDisabled(), "Next was not disabled on the last slide");
  await page.getByRole("button", { name: "Previous slide" }).click();
  check(await page.evaluate(() => document.activeElement?.id) === "slide-title-2", "Previous did not focus the restored heading");
  await page.getByRole("link", { name: "Slide 1", exact: true }).click();
  check(await page.evaluate(() => document.activeElement?.id) === "slide-title-1", "Navigation link did not focus its destination heading");
  check(await page.evaluate(() => Object.isFrozen(window.StoryCanvasAccessiblePlayer) && Object.isFrozen(window.StoryCanvasAccessiblePlayer.state())), "Public runtime API/state are mutable in a real browser");
  check(await page.evaluate(() => !window.StoryCanvasAccessiblePlayer.goTo(0) && window.StoryCanvasAccessiblePlayer.state().slide === 1), "Invalid public navigation changed browser state");
  check(await page.evaluate(() => getComputedStyle(document.body).scrollBehavior) === "auto", "Reduced-motion policy was not honored");

  // Leave the page first: going from index.html to index.html#slide-2 is a same-document fragment change, not an initial load.
  await page.goto("about:blank");
  await page.goto(pathToFileURL(path.join(root, "index.html")).href + "#slide-2", { waitUntil: "load" });
  check(await page.evaluate(() => window.StoryCanvasAccessiblePlayer.state().slide) === 2, "Valid initial fragment was not honored");
  check(await page.evaluate(() => document.activeElement === document.body), "Initial fragment stole focus");
  await page.evaluate(() => { location.hash = "#slide-3"; });
  await page.waitForFunction(() => window.StoryCanvasAccessiblePlayer.state().slide === 3, null, { timeout: 2000 }).catch(() => {});
  check(await page.evaluate(() => window.StoryCanvasAccessiblePlayer.state().slide === 3 && !document.getElementById("slide-3").hidden && document.activeElement === document.getElementById("slide-title-3")), "Post-load fragment change did not show and focus its slide");
  await page.goBack();
  await page.waitForFunction(() => window.StoryCanvasAccessiblePlayer.state().slide === 2, null, { timeout: 2000 }).catch(() => {});
  check(await page.evaluate(() => window.StoryCanvasAccessiblePlayer.state().slide === 2 && !document.getElementById("slide-2").hidden), "Back after a fragment change did not return to the previous slide");

  await page.goto(pathToFileURL(path.join(root, "invalid.html")).href, { waitUntil: "load" });
  check(await page.evaluate(() => !window.StoryCanvasAccessiblePlayer), "Invalid control DOM exposed an active player API");
  check((await page.getByRole("status").textContent())?.includes("all course sections remain visible"), "Invalid DOM did not announce progressive fallback");
  check((await page.locator(".slide-section").evaluateAll(nodes => nodes.every(node => !node.hidden))), "Invalid DOM hid content instead of failing all-visible");
  check(network.length === 0, "Fallback page requested an HTTP(S) resource");
  await context.close();
  console.log(JSON.stringify({ browser: "Chromium", runtime: path.relative(process.cwd(), runtimePath), assertions, networkRequests: network.length, status: "passed" }));
} catch (error) {
  const lines = String(error?.message || error)
    .replace(/\u001b\[[0-9;]*m/g, "")
    .split(/\r?\n/)
    .filter(line => !/^\s*(?:-\s*)?<launching>/.test(line));
  const detail = lines.slice(0, 14).join("\n").slice(0, 2000);
  console.error(JSON.stringify({
    browser: "Chromium",
    runtime: path.relative(process.cwd(), runtimePath),
    assertions,
    status: "failed-or-blocked",
    detail
  }));
  process.exitCode = 1;
} finally {
  if (browser) await browser.close();
  fs.rmSync(root, { recursive: true, force: true });
}
