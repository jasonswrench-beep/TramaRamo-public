import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import vm from "node:vm";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const bootstrapPath = path.resolve(here, "../../src/TramaRamo.Core/Resources/storycanvas-scorm12-course.js");
const source = fs.readFileSync(bootstrapPath, "utf8");
assert.equal(source.charCodeAt(0) === 0xFEFF, false, "bootstrap gained a UTF-8 BOM");

function harness(options = {}) {
  const calls = [];
  const windowEvents = new Map();
  const documentEvents = new Map();
  const buttonEvents = new Map();
  const state = { initialized: false, finished: false, dirty: options.dirty ?? false, committed: false };
  const result = (ok, message) => ({ ok, message });
  const runtime = {
    initialize() { calls.push("initialize"); if (options.initialize === false) return result(false, "init failed"); state.initialized = true; return result(true, "initialized"); },
    setCompletion(value) { calls.push("completion:" + value); if (options.completion === false) return result(false, "completion failed"); state.dirty = true; return result(true, "completion accepted"); },
    commit() { calls.push("commit"); if (options.commit === false) return result(false, "commit failed"); state.dirty = false; state.committed = true; return result(true, "committed"); },
    finish() { calls.push("finish"); if (options.finish === false) return result(false, "finish failed"); state.finished = true; return result(true, "finished"); },
    state() { return { ...state }; }
  };
  const button = options.missingButton ? null : { disabled: true, addEventListener(name, callback) { buttonEvents.set(name, callback); } };
  const status = options.missingStatus ? null : { textContent: "" };
  const window = {
    StoryCanvasScorm12: options.missingRuntime ? null : runtime,
    addEventListener(name, callback) { windowEvents.set(name, callback); }
  };
  const document = {
    readyState: options.readyState ?? "loading",
    addEventListener(name, callback) { documentEvents.set(name, callback); },
    getElementById(id) { return id === "storycanvas-finish-course" ? button : id === "storycanvas-lms-status" ? status : null; }
  };
  vm.runInContext(source, vm.createContext({ window, document }), { filename: bootstrapPath, timeout: 1000 });
  return { calls, state, runtime, button, status, windowEvents, documentEvents, buttonEvents };
}

let assertions = 0;
function check(value, message) { assertions += 1; assert.ok(value, message); }

{
  const h = harness();
  check(h.calls.length === 0, "bootstrap called the LMS runtime on load");
  check(h.documentEvents.has("DOMContentLoaded") && h.windowEvents.has("pagehide"), "lifecycle handlers were not registered");
  h.documentEvents.get("DOMContentLoaded")();
  check(h.calls.join("|") === "initialize" && h.button.disabled === false, "DOM-ready did not initialize and enable completion");
  check(h.status.textContent.includes("Completion is reported only"), "ready message lost explicit-completion boundary");
  h.buttonEvents.get("click")();
  check(h.calls.join("|") === "initialize|completion:completed|commit|finish", "explicit completion call order changed");
  check(h.state.finished && h.button.disabled && h.status.textContent.includes("committed"), "successful completion did not retain final UI/runtime state");
  h.buttonEvents.get("click")();
  check(h.calls.length === 4, "repeated finish click called the runtime again");
}

{
  const h = harness();
  h.documentEvents.get("DOMContentLoaded")();
  h.windowEvents.get("pagehide")();
  check(h.calls.join("|") === "initialize|finish", "incomplete page hide reported completion or skipped finish");
  check(h.calls.every(value => !value.startsWith("completion:")), "page hide inferred completion");
}

{
  const h = harness({ dirty: true });
  h.documentEvents.get("DOMContentLoaded")();
  h.windowEvents.get("pagehide")();
  check(h.calls.join("|") === "initialize|commit|finish", "dirty page hide did not commit before finish");
}

{
  const h = harness({ initialize: false });
  h.documentEvents.get("DOMContentLoaded")();
  check(h.button.disabled && h.status.textContent.includes("could not initialize") && h.calls.join("|") === "initialize", "initialization failure did not remain explicit and inert");
  h.windowEvents.get("pagehide")();
  check(h.calls.length === 1, "failed initialization was finished on page hide");
}

for (const failure of ["completion", "commit", "finish"]) {
  const h = harness({ [failure]: false });
  h.documentEvents.get("DOMContentLoaded")();
  h.buttonEvents.get("click")();
  check(!h.button.disabled && h.status.textContent.toLowerCase().includes(failure), failure + " failure was not retryable and visible");
  if (failure === "completion") check(h.calls.join("|") === "initialize|completion:completed", "completion failure continued into commit");
  if (failure === "commit") check(h.calls.join("|") === "initialize|completion:completed|commit", "commit failure continued into finish");
}

for (const missing of ["missingButton", "missingStatus", "missingRuntime"]) {
  const h = harness({ [missing]: true });
  h.documentEvents.get("DOMContentLoaded")();
  check(h.calls.length === 0, missing + " still initialized the runtime");
}

{
  const h = harness({ readyState: "complete" });
  check(h.calls.join("|") === "initialize" && h.buttonEvents.has("click"), "already-ready document did not initialize exactly once");
}

console.log(JSON.stringify({ bootstrap: path.relative(process.cwd(), bootstrapPath), assertions, status: "passed" }));
