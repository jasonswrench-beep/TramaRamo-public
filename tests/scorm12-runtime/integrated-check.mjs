import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import vm from "node:vm";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const runtimeSource = fs.readFileSync(path.resolve(here, "../../src/TramaRamo.Core/Resources/storycanvas-scorm12-runtime.js"), "utf8");
const bootstrapSource = fs.readFileSync(path.resolve(here, "../../src/TramaRamo.Core/Resources/storycanvas-scorm12-course.js"), "utf8");

function integrated(options = {}) {
  const calls = [];
  const values = new Map();
  let lastError = "0";
  const settings = { commit: options.commit ?? true };
  const api = {
    LMSInitialize(value) { calls.push(["LMSInitialize", value]); return "true"; },
    LMSFinish(value) { calls.push(["LMSFinish", value]); return "true"; },
    LMSGetValue(name) { calls.push(["LMSGetValue", name]); return values.get(name) ?? ""; },
    LMSSetValue(name, value) { calls.push(["LMSSetValue", name, value]); values.set(name, value); lastError = "0"; return "true"; },
    LMSCommit(value) { calls.push(["LMSCommit", value]); if (!settings.commit) { lastError = "101"; return "false"; } lastError = "0"; return "true"; },
    LMSGetLastError() { calls.push(["LMSGetLastError"]); return lastError; },
    LMSGetErrorString(code) { calls.push(["LMSGetErrorString", code]); return code === "101" ? "General exception" : "No error"; },
    LMSGetDiagnostic(value) { calls.push(["LMSGetDiagnostic", value]); return "diagnostic"; }
  };
  const parent = { API: api }; parent.parent = parent;
  const windowEvents = new Map();
  const documentEvents = new Map();
  const buttonEvents = new Map();
  const button = { disabled: true, addEventListener(name, callback) { buttonEvents.set(name, callback); } };
  const status = { textContent: "Course tracking has not initialized." };
  const window = { parent, opener: null, addEventListener(name, callback) { windowEvents.set(name, callback); } };
  const document = {
    readyState: "loading",
    addEventListener(name, callback) { documentEvents.set(name, callback); },
    getElementById(id) { return id === "storycanvas-finish-course" ? button : id === "storycanvas-lms-status" ? status : null; }
  };
  const context = vm.createContext({ window, document, Object, Number, String, RegExp });
  vm.runInContext(runtimeSource, context, { filename: "storycanvas-scorm12-runtime.js", timeout: 1000 });
  vm.runInContext(bootstrapSource, context, { filename: "storycanvas-scorm12-course.js", timeout: 1000 });
  return { api, calls, values, settings, window, document, button, status, windowEvents, documentEvents, buttonEvents };
}

let assertions = 0;
function check(value, message) { assertions += 1; assert.ok(value, message); }

{
  const h = integrated();
  check(h.calls.length === 0, "combined resources called the LMS before DOM-ready");
  h.documentEvents.get("DOMContentLoaded")();
  check(h.calls.map(call => call[0]).join("|") === "LMSInitialize", "combined initialization call sequence changed");
  check(h.button.disabled === false && h.status.textContent.includes("Completion is reported only"), "combined ready state lost explicit completion UI");
  h.buttonEvents.get("click")();
  check(h.calls.filter(call => ["LMSInitialize", "LMSSetValue", "LMSCommit", "LMSFinish"].includes(call[0])).map(call => call[0]).join("|") === "LMSInitialize|LMSSetValue|LMSCommit|LMSFinish", "combined completion lifecycle order changed");
  check(h.values.get("cmi.core.lesson_status") === "completed", "combined completion used the wrong SCORM 1.2 key/value");
  check(h.window.StoryCanvasScorm12.state().finished && h.window.StoryCanvasScorm12.state().committed, "combined runtime did not finish committed");
  check(h.status.textContent.includes("committed") && h.button.disabled, "combined completion UI did not reach its stable success state");
  h.windowEvents.get("pagehide")();
  check(h.calls.filter(call => call[0] === "LMSFinish").length === 1, "page hide repeated an already finished LMS session");
}

{
  const h = integrated();
  h.documentEvents.get("DOMContentLoaded")();
  h.windowEvents.get("pagehide")();
  check(!h.values.has("cmi.core.lesson_status"), "incomplete page hide inferred completion in the combined resources");
  check(h.calls.filter(call => ["LMSSetValue", "LMSCommit", "LMSFinish"].includes(call[0])).map(call => call[0]).join("|") === "LMSFinish", "clean incomplete page hide performed extra data calls");
}

{
  const h = integrated({ commit: false });
  h.documentEvents.get("DOMContentLoaded")();
  h.buttonEvents.get("click")();
  check(!h.window.StoryCanvasScorm12.state().finished && h.window.StoryCanvasScorm12.state().dirty, "combined commit failure lost dirty unfinished state");
  check(h.status.textContent.includes("General exception") && !h.button.disabled, "combined LMS diagnostic was not visible and retryable");
  check(h.calls.every(call => call[0] !== "LMSFinish"), "combined commit failure continued into LMSFinish");
  h.settings.commit = true;
  h.buttonEvents.get("click")();
  check(h.window.StoryCanvasScorm12.state().finished && h.values.get("cmi.core.lesson_status") === "completed", "combined retry did not commit and finish explicit completion");
}

console.log(JSON.stringify({ assertions, status: "passed", resources: ["storycanvas-scorm12-runtime.js", "storycanvas-scorm12-course.js"] }));
