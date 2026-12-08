import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import vm from "node:vm";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const runtimePath = path.resolve(here, "../../src/TramaRamo.Core/Resources/storycanvas-scorm12-runtime.js");
const source = fs.readFileSync(runtimePath, "utf8");
assert.equal(source.charCodeAt(0) === 0xFEFF, false, "runtime gained a UTF-8 BOM");

function createApi(options = {}) {
  const calls = [];
  const values = new Map([["cmi.suspend_data", options.suspendData ?? ""]]);
  let lastError = "0";
  const api = {
    calls,
    values,
    LMSInitialize(value) { calls.push(["LMSInitialize", value]); return options.initialize ?? "true"; },
    LMSFinish(value) { calls.push(["LMSFinish", value]); return options.finish ?? "true"; },
    LMSGetValue(name) { calls.push(["LMSGetValue", name]); lastError = options.getError ?? "0"; return values.get(name) ?? ""; },
    LMSSetValue(name, value) {
      calls.push(["LMSSetValue", name, value]);
      if (options.rejectSet === name) { lastError = "405"; return "false"; }
      values.set(name, value); lastError = "0"; return "true";
    },
    LMSCommit(value) { calls.push(["LMSCommit", value]); return options.commit ?? "true"; },
    LMSGetLastError() { calls.push(["LMSGetLastError"]); return lastError; },
    LMSGetErrorString(code) { calls.push(["LMSGetErrorString", code]); return code === "405" ? "Incorrect Data Type" : "General error"; },
    LMSGetDiagnostic(value) { calls.push(["LMSGetDiagnostic", value]); return "diagnostic"; }
  };
  if (options.throwInitialize) api.LMSInitialize = () => { throw new Error("initialize"); };
  return api;
}

function load(window) {
  const context = vm.createContext({ window, Object, Number, String, RegExp });
  vm.runInContext(source, context, { filename: runtimePath, timeout: 1000 });
  return window.StoryCanvasScorm12;
}

let assertions = 0;
function check(value, message) { assertions += 1; assert.ok(value, message); }

{
  const api = createApi();
  const openerApi = createApi();
  const parent = { API: api }; parent.parent = parent;
  const opener = { API: openerApi }; opener.parent = opener;
  const own = { parent, opener };
  const runtime = load(own);
  check(api.calls.length === 0 && openerApi.calls.length === 0, "loading called an LMS");
  check(runtime.initialize().ok, "parent API did not initialize");
  check(api.calls.length === 1 && api.calls[0][0] === "LMSInitialize" && openerApi.calls.length === 0, "parent-before-opener order changed");
  check(runtime.initialize().ok && api.calls.filter(call => call[0] === "LMSInitialize").length === 1, "initialize was not idempotent");
  check(runtime.setCompletion("completed").ok, "valid completion failed");
  check(runtime.setScore(87.5, 0, 100).ok, "valid score failed");
  check(runtime.writeSuspendData('{"slide":3}').ok, "valid suspend data failed");
  check(!runtime.finish().ok && runtime.finish().code === "STORYCANVAS_COMMIT_REQUIRED", "dirty finish reached the LMS");
  check(api.calls.every(call => call[0] !== "LMSFinish"), "dirty finish called LMSFinish");
  check(runtime.commit().ok && runtime.finish().ok, "commit/finish sequence failed");
  check(api.values.get("cmi.core.lesson_status") === "completed", "completion key/value changed");
  check(api.values.get("cmi.core.score.min") === "0" && api.values.get("cmi.core.score.max") === "100" && api.values.get("cmi.core.score.raw") === "87.5", "score keys/order values changed");
  check(api.calls.filter(call => call[0] === "LMSSetValue").slice(1, 4).map(call => call[1]).join("|") === "cmi.core.score.min|cmi.core.score.max|cmi.core.score.raw", "score write order changed");
  check(runtime.state().finished && !runtime.state().dirty && runtime.state().committed, "final state evidence changed");
  check(!runtime.commit().ok && runtime.commit().code === "STORYCANVAS_FINISHED", "post-finish call was accepted");
}

{
  const api = createApi({ suspendData: "resume-✓" });
  const top = { API: api }; top.parent = top;
  const own = { parent: null, opener: { parent: top } }; own.parent = own;
  const runtime = load(own);
  check(runtime.initialize().ok, "opener-chain API did not initialize");
  const read = runtime.readSuspendData();
  check(read.ok && read.value === "resume-✓", "suspend data read changed value");
  check(runtime.writeSuspendData("a".repeat(4096)).ok, "4096-byte suspend data was rejected");
  check(!runtime.writeSuspendData("a".repeat(4097)).ok, "oversized suspend data was accepted");
  check(!runtime.writeSuspendData("😀".repeat(1025)).ok, "oversized multibyte suspend data was accepted");
  check(!runtime.writeSuspendData("\uD800").ok, "invalid Unicode suspend data was accepted");
  check(runtime.writeResumeState('{"slide":4}').ok, "explicit resume-state write failed");
  check(api.values.get("cmi.suspend_data") === '{"slide":4}' && api.values.get("cmi.core.exit") === "suspend", "resume-state write lost suspend-data/exit values");
  check(runtime.clearResumeExit().ok && api.values.get("cmi.core.exit") === "", "resume-exit clearing failed");
  const beforeExitValidation = api.calls.length;
  check(runtime.writeResumeState("a".repeat(4097)).code === "STORYCANVAS_INVALID_SUSPEND_DATA", "oversized resume state was accepted");
  check(api.calls.length === beforeExitValidation, "invalid resume state reached the LMS");
}

{
  const own = {}; own.parent = own; own.opener = null;
  const runtime = load(own);
  check(!runtime.setCompletion("completed").ok, "pre-initialize set was accepted");
  check(!runtime.initialize().ok && runtime.initialize().code === "STORYCANVAS_API_NOT_FOUND", "missing API was accepted");
}

{
  const incomplete = createApi(); delete incomplete.LMSGetDiagnostic;
  const own = { API: incomplete }; own.parent = own;
  check(!load(own).initialize().ok, "incomplete API was accepted");
}

{
  let current = { API: createApi() }; current.parent = current;
  for (let index = 0; index < 33; index += 1) current = { parent: current };
  current.opener = null;
  check(!load(current).initialize().ok, "API beyond the parent-depth limit was accepted");
}

{
  const api = createApi();
  const own = { API: api }; own.parent = own;
  const runtime = load(own);
  check(runtime.initialize().ok, "validation fixture did not initialize");
  const before = api.calls.length;
  check(!runtime.setCompletion("COMPLETE").ok && !runtime.setCompletion(1).ok, "invalid completion was accepted");
  check(!runtime.setScore(Number.NaN, 0, 100).ok && !runtime.setScore(101, 0, 100).ok && !runtime.setScore(40, 50, 100).ok && !runtime.setScore(1.23456, 0, 100).ok, "invalid score was accepted");
  check(api.calls.length === before, "invalid local values reached the LMS");
}

{
  const api = createApi({ rejectSet: "cmi.core.score.max" });
  const own = { API: api }; own.parent = own;
  const runtime = load(own);
  check(runtime.initialize().ok, "rejection fixture did not initialize");
  const result = runtime.setScore(80, 0, 100);
  check(!result.ok && result.code === "405" && result.message.includes("Incorrect Data Type"), "LMS failure lost error evidence");
  check(runtime.state().dirty && !runtime.finish().ok, "partial LMS write did not retain dirty/commit boundary");
}

{
  const api = createApi({ initialize: "false" });
  const own = { API: api }; own.parent = own;
  check(!load(own).initialize().ok, "false initialization was accepted");
  const throwing = createApi({ throwInitialize: true });
  const throwingOwn = { API: throwing }; throwingOwn.parent = throwingOwn;
  check(load(throwingOwn).initialize().code === "STORYCANVAS_LMS_EXCEPTION", "initialization exception escaped");
}

{
  const api = createApi();
  const own = { API: api, opener: { API: createApi() } };
  Object.defineProperty(own, "parent", { get() { throw new Error("cross-origin"); } });
  const runtime = load(own);
  check(runtime.initialize().ok, "own-window API was lost to parent access guard");
}

console.log(JSON.stringify({ runtime: path.relative(process.cwd(), runtimePath), assertions, status: "passed" }));
