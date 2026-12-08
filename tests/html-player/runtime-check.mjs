import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import vm from "node:vm";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const runtimePath = path.resolve(here, "../../src/TramaRamo.Core/Resources/storycanvas-html-player.js");
const source = fs.readFileSync(runtimePath, "utf8");
assert.equal(source.charCodeAt(0) === 0xFEFF, false, "player runtime gained a UTF-8 BOM");

function harness(count = 3, options = {}) {
  const documentEvents = new Map();
  const buttons = new Map();
  const links = [];
  const sections = [];
  for (let index = 0; index < count; index += 1) {
    const heading = { textContent: "Slide " + (index + 1), focused: 0, attributes: new Map(), setAttribute(name, value) { this.attributes.set(name, value); }, focus() { this.focused += 1; } };
    sections.push({ id: "slide-" + (index + 1), hidden: false, heading, querySelector(name) { return name === "h2" ? heading : null; } });
    const events = new Map(); const attributes = new Map([["href", "#slide-" + (index + 1)]]);
    links.push({ events, attributes, getAttribute(name) { return attributes.get(name) ?? null; }, setAttribute(name, value) { attributes.set(name, value); }, removeAttribute(name) { attributes.delete(name); }, addEventListener(name, callback) { events.set(name, callback); } });
  }
  if (options.badIdentity && sections[1]) sections[1].id = "wrong";
  function button(id) { const events = new Map(); const value = { id, disabled: false, events, addEventListener(name, callback) { events.set(name, callback); } }; buttons.set(id, value); return value; }
  const previous = options.missingPrevious ? null : button("storycanvas-player-previous");
  const next = button("storycanvas-player-next");
  const position = { textContent: "" };
  const document = {
    readyState: options.readyState ?? "loading",
    addEventListener(name, callback) { documentEvents.set(name, callback); },
    getElementById(id) { if (id === "storycanvas-player-previous") return previous; if (id === "storycanvas-player-next") return next; if (id === "storycanvas-player-position") return position; return null; },
    querySelectorAll(selector) { return selector === ".slide-section" ? sections : links; }
  };
  const windowEvents = new Map();
  const window = { location: { hash: options.hash ?? "" } };
  if (!options.noWindowEvents) window.addEventListener = (name, callback) => { windowEvents.set(name, callback); };
  vm.runInContext(source, vm.createContext({ window, document, Number, Object, Array }), { filename: runtimePath, timeout: 1000 });
  return { window, windowEvents, documentEvents, previous, next, position, sections, links };
}

let assertions = 0;
function check(value, message) { assertions += 1; assert.ok(value, message); }

{
  const h = harness();
  check(!h.window.StoryCanvasAccessiblePlayer && h.sections.every(section => !section.hidden), "runtime changed progressive content before DOM ready");
  check(h.documentEvents.has("DOMContentLoaded"), "runtime did not wait for DOM ready");
  h.documentEvents.get("DOMContentLoaded")();
  check(h.window.StoryCanvasAccessiblePlayer.state().slide === 1 && h.window.StoryCanvasAccessiblePlayer.state().count === 3, "initial state is wrong");
  check(h.sections.map(section => section.hidden).join("|") === "false|true|true", "initial progressive sections were not reduced to one slide");
  check(h.links[0].attributes.get("aria-current") === "page" && !h.links[1].attributes.has("aria-current"), "current navigation link is not exposed");
  check(h.previous.disabled && !h.next.disabled && h.position.textContent === "Slide 1 of 3: Slide 1", "initial controls/status are wrong");
  h.next.events.get("click")();
  check(h.window.StoryCanvasAccessiblePlayer.state().slide === 2 && !h.previous.disabled && !h.next.disabled, "Next did not move exactly one slide");
  check(h.sections[1].heading.focused === 1 && h.sections[1].heading.attributes.get("tabindex") === "-1", "Next did not focus the destination heading");
  h.next.events.get("click")(); h.next.events.get("click")();
  check(h.window.StoryCanvasAccessiblePlayer.state().slide === 3 && h.next.disabled, "Next crossed the final boundary");
  h.previous.events.get("click")();
  check(h.window.StoryCanvasAccessiblePlayer.state().slide === 2, "Previous did not move exactly one slide");
  let prevented = false; h.links[0].events.get("click")({ preventDefault() { prevented = true; } });
  check(prevented && h.window.StoryCanvasAccessiblePlayer.state().slide === 1 && h.sections[0].heading.focused === 1, "navigation link did not prevent scroll and focus its slide");
  check(h.window.StoryCanvasAccessiblePlayer.goTo(3) && h.window.StoryCanvasAccessiblePlayer.state().slide === 3, "public bounded navigation failed");
  check(!h.window.StoryCanvasAccessiblePlayer.goTo(0) && !h.window.StoryCanvasAccessiblePlayer.goTo(4) && h.window.StoryCanvasAccessiblePlayer.state().slide === 3, "invalid public navigation changed state");
  check(Object.isFrozen(h.window.StoryCanvasAccessiblePlayer) && Object.isFrozen(h.window.StoryCanvasAccessiblePlayer.state()), "runtime API/state are mutable");
}

{
  const h = harness(3, { readyState: "complete", hash: "#slide-2" });
  check(h.window.StoryCanvasAccessiblePlayer.state().slide === 2 && h.sections[1].heading.focused === 0, "valid initial fragment was not honored without stealing focus");
  check(h.windowEvents.has("hashchange"), "runtime does not follow fragment changes after load");
  h.window.location.hash = "#slide-3"; h.windowEvents.get("hashchange")();
  check(h.window.StoryCanvasAccessiblePlayer.state().slide === 3 && h.sections[2].heading.focused === 1 && h.position.textContent === "Slide 3 of 3: Slide 3", "post-load fragment change did not move to and focus its slide");
  for (const hash of ["#slide-9", "#slide-0", "#other", ""]) { h.window.location.hash = hash; h.windowEvents.get("hashchange")(); }
  check(h.window.StoryCanvasAccessiblePlayer.state().slide === 3 && h.sections[2].heading.focused === 1, "invalid post-load fragments changed state or focus");
}

{
  const h = harness(3, { readyState: "complete", hash: "#slide-2", noWindowEvents: true });
  check(h.window.StoryCanvasAccessiblePlayer.state().slide === 2, "runtime failed where window events are unavailable");
}

for (const options of [{ missingPrevious: true }, { badIdentity: true }]) {
  const h = harness(3, options); h.documentEvents.get("DOMContentLoaded")();
  check(!h.window.StoryCanvasAccessiblePlayer && h.sections.every(section => !section.hidden) && h.position.textContent.includes("all course sections remain visible"), "invalid DOM did not fail progressively");
}

{
  const h = harness(257); h.documentEvents.get("DOMContentLoaded")();
  check(!h.window.StoryCanvasAccessiblePlayer && h.sections.every(section => !section.hidden), "runtime accepted more than 256 slides");
}

console.log(JSON.stringify({ runtime: path.relative(process.cwd(), runtimePath), assertions, status: "passed" }));
