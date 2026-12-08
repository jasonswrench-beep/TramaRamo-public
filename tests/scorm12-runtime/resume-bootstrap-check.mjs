import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import vm from "node:vm";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const resource = path.resolve(here, "../../src/TramaRamo.Core/Resources/storycanvas-scorm12-course-resume.js");
const source = fs.readFileSync(resource, "utf8");

function harness(options = {}) {
  const calls = [];
  const events = new Map();
  const docEvents = new Map();
  const buttonEvents = new Map();
  const state = { initialized: false, finished: false, dirty: false };
  const ok = (value = undefined) => value === undefined ? { ok: true, message: "ok" } : { ok: true, message: "ok", value };
  const runtime = {
    initialize() { calls.push("initialize"); state.initialized = true; return ok(); },
    readSuspendData() { calls.push("read"); return options.readFailure ? { ok: false, message: "read failed" } : ok(options.stored ?? ""); },
    writeResumeState(value) { calls.push("write:" + value); if (options.writeFailure) return { ok: false, message: "write failed" }; state.dirty = true; return ok(); },
    clearResumeExit() { calls.push("clear"); state.dirty = true; return ok(); },
    setCompletion(value) { calls.push("completion:" + value); state.dirty = true; return ok(); },
    commit() { calls.push("commit"); state.dirty = false; return ok(); },
    finish() { calls.push("finish"); state.finished = true; return ok(); },
    state() { return { ...state }; }
  };
  const locationModel = {
    restore(_document, location, value) { calls.push("restore:" + value); if (options.restoreFailure) return { ok: false }; location.hash = "#slide-2"; return { ok: true }; },
    capture() { calls.push("capture"); return options.captureFailure ? { ok: false } : { ok: true, value: '{"schema":"storycanvas-resume-v1","slide":2}' }; }
  };
  const button = { disabled: true, addEventListener(name, callback) { buttonEvents.set(name, callback); } };
  const status = { textContent: "" };
  const window = { StoryCanvasScorm12: runtime, StoryCanvasScorm12Location: locationModel, location: { hash: "#slide-1" }, addEventListener(name, callback) { events.set(name, callback); } };
  const document = { readyState: "loading", addEventListener(name, callback) { docEvents.set(name, callback); }, getElementById(id) { return id === "storycanvas-finish-course" ? button : status; } };
  vm.runInContext(source, vm.createContext({ window, document }), { filename: resource, timeout: 1000 });
  return { calls, state, window, button, status, events, docEvents, buttonEvents };
}

let assertions = 0;
function check(value, message) { assertions += 1; assert.ok(value, message); }

{
  const h = harness({ stored: '{"schema":"storycanvas-resume-v1","slide":2}' });
  check(h.calls.length === 0, "resume bootstrap called runtime on load");
  h.docEvents.get("DOMContentLoaded")();
  check(h.calls.join("|") === 'initialize|read|restore:{"schema":"storycanvas-resume-v1","slide":2}', "stored location initialization order changed");
  check(h.window.location.hash === "#slide-2" && h.status.textContent.includes("restored"), "stored location was not reflected in location/status");
  h.buttonEvents.get("click")();
  check(h.calls.slice(-4).join("|") === "clear|completion:completed|commit|finish", "completed resume session did not clear exit before completion/commit/finish");
}

{
  const h = harness(); h.docEvents.get("DOMContentLoaded")(); h.events.get("pagehide")();
  check(h.calls.slice(-4).join("|") === 'capture|write:{"schema":"storycanvas-resume-v1","slide":2}|commit|finish', "incomplete page hide did not capture/write/commit/finish");
  check(!h.calls.some(call => call.startsWith("completion:")), "incomplete resume path inferred completion");
}

{
  const h = harness({ captureFailure: true }); h.docEvents.get("DOMContentLoaded")(); h.events.get("pagehide")();
  check(h.calls.slice(-2).join("|") === "capture|finish", "capture failure did not finish cleanly without invented state");
}

{
  const h = harness({ writeFailure: true }); h.docEvents.get("DOMContentLoaded")(); h.events.get("pagehide")();
  check(!h.state.finished && h.calls.at(-1).startsWith("write:"), "resume write failure continued into commit/finish");
}

{
  const h = harness({ stored: "bad", restoreFailure: true }); h.docEvents.get("DOMContentLoaded")();
  check(!h.button.disabled && h.status.textContent.includes("outside this course"), "invalid stored state blocked normal course completion");
}

console.log(JSON.stringify({ assertions, status: "passed", resource: path.relative(process.cwd(), resource) }));
