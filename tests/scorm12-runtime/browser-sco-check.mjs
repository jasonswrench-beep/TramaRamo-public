// Real-browser check of an exported StoryCanvas SCORM 1.2 resume runtime folder against a local synthetic LMS API.
// 1. Generate real output through the same Core chain as the HTML export dialog (three slides, verified by Core):
//      dotnet run --project tests/scorm12-runtime/output-generator -c Release -- <fresh folder>
// 2. STORYCANVAS_SCORM_OUTPUT=<fresh folder>/scorm-runtime STORYCANVAS_PLAYWRIGHT_MODULE=<playwright> node tests/scorm12-runtime/browser-sco-check.mjs
// Everything is served from memory/disk through request routing under http://lms.test/; any other request is aborted and counted.
// This is a synthetic harness: it is not LMS, PIF or SCORM conformance certification, and nothing is uploaded.
import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.STORYCANVAS_PLAYWRIGHT_MODULE || "playwright");
const output = process.env.STORYCANVAS_SCORM_OUTPUT;
if (!output || !fs.existsSync(path.join(output, "index.html"))) {
  console.log(JSON.stringify({ status: "failed-or-blocked", detail: "Set STORYCANVAS_SCORM_OUTPUT to an exported scorm-runtime folder." }));
  process.exit(1);
}

const lmsPage = `<!doctype html><html lang="en"><head><meta charset="utf-8"><title>Synthetic LMS</title><script>
window.LMS = { calls: [], values: {}, initResult: "true", commitFailures: 0, lastError: "0", frameState: () => {
  const frame = document.getElementById("sco"); try { return frame && frame.contentDocument ? frame.contentDocument.readyState : "none"; } catch (_) { return "cross-origin"; } } };
const record = (name, args) => window.LMS.calls.push({ name, args: Array.from(args), readyState: window.LMS.frameState() });
if (!location.search.includes("noapi")) window.API = {
  LMSInitialize() { record("LMSInitialize", arguments); window.LMS.lastError = window.LMS.initResult === "true" ? "0" : "101"; return window.LMS.initResult; },
  LMSFinish() { record("LMSFinish", arguments); return "true"; },
  LMSGetValue(name) { record("LMSGetValue", arguments); window.LMS.lastError = "0"; return Object.prototype.hasOwnProperty.call(window.LMS.values, name) ? window.LMS.values[name] : ""; },
  LMSSetValue(name, value) { record("LMSSetValue", arguments); window.LMS.values[name] = String(value); window.LMS.lastError = "0"; return "true"; },
  LMSCommit() { record("LMSCommit", arguments); if (window.LMS.commitFailures > 0) { window.LMS.commitFailures -= 1; window.LMS.lastError = "101"; return "false"; } window.LMS.lastError = "0"; return "true"; },
  LMSGetLastError() { record("LMSGetLastError", arguments); return window.LMS.lastError; },
  LMSGetErrorString(code) { record("LMSGetErrorString", arguments); return code === "101" ? "General exception" : "No error"; },
  LMSGetDiagnostic() { record("LMSGetDiagnostic", arguments); return "synthetic diagnostic"; }
};
window.launch = (hash) => { document.getElementById("sco").src = "/sco/index.html" + (hash || ""); };
</script></head><body><iframe id="sco" title="Course" style="width:1000px;height:700px"></iframe></body></html>`;

const types = { ".html": "text/html; charset=utf-8", ".js": "text/javascript; charset=utf-8", ".css": "text/css; charset=utf-8", ".json": "application/json", ".png": "image/png", ".jpg": "image/jpeg", ".jpeg": "image/jpeg" };
let assertions = 0; const blocked = [];
function check(value, message) { assertions += 1; assert.ok(value, message); }

const browser = await chromium.launch({ headless: true });
try {
  async function session(options = {}) {
    const page = await browser.newPage();
    await page.route("**/*", async route => {
      const url = new URL(route.request().url());
      if (url.origin !== "http://lms.test") { blocked.push(url.href); return route.abort(); }
      if (url.pathname === "/lms.html") return route.fulfill({ status: 200, contentType: types[".html"], body: lmsPage });
      if (url.pathname.startsWith("/sco/")) {
        const relative = decodeURIComponent(url.pathname.slice(5));
        const file = path.resolve(output, relative);
        if (!file.startsWith(path.resolve(output) + path.sep) || !fs.existsSync(file) || !fs.statSync(file).isFile()) return route.fulfill({ status: 404, body: "" });
        return route.fulfill({ status: 200, contentType: types[path.extname(file).toLowerCase()] || "application/octet-stream", body: fs.readFileSync(file) });
      }
      return route.fulfill({ status: 404, body: "" });
    });
    await page.goto("http://lms.test/lms.html" + (options.noApi ? "?noapi" : ""), { waitUntil: "load" });
    await page.evaluate(o => { if (window.LMS) { Object.assign(window.LMS.values, o.values || {}); if (o.initResult) window.LMS.initResult = o.initResult; window.LMS.commitFailures = o.commitFailures || 0; } }, options);
    await page.evaluate(hash => window.launch(hash), options.hash || "");
    await page.waitForFunction(() => { const f = document.getElementById("sco"); return f.contentDocument && f.contentDocument.readyState === "complete" && f.contentDocument.getElementById("storycanvas-lms-status"); });
    const frame = page.frames().find(f => f.url().startsWith("http://lms.test/sco/"));
    const calls = () => page.evaluate(() => window.LMS ? window.LMS.calls.map(c => ({ ...c })) : []);
    const status = () => frame.locator("#storycanvas-lms-status").textContent();
    const leave = async () => { await page.evaluate(() => { document.getElementById("sco").src = "about:blank"; }); await page.waitForFunction(() => document.getElementById("sco").contentDocument?.URL === "about:blank"); };
    return { page, frame, calls, status, leave };
  }
  const names = list => list.map(call => call.name);
  const sets = list => list.filter(call => call.name === "LMSSetValue").map(call => call.args[0] + "=" + call.args[1]);

  // 1. Fresh session: no call before DOM-ready, explicit keyboard completion, commit, finish, no repeat on leave.
  {
    const s = await session();
    let calls = await s.calls();
    check(calls.length >= 1 && calls.every(call => call.readyState !== "loading"), "An LMS call happened before the course document was ready");
    check(names(calls)[0] === "LMSInitialize" && names(calls).filter(n => n === "LMSInitialize").length === 1, "Initialization was missing or repeated");
    check(names(calls).includes("LMSGetValue") && calls.some(c => c.name === "LMSGetValue" && c.args[0] === "cmi.suspend_data"), "Stored location was not read after initialization");
    const button = s.frame.getByRole("button", { name: "Finish course" });
    check(await button.isEnabled(), "The completion button stayed disabled after initialization");
    check((await s.status()).includes("Course tracking is ready"), "The ready status was not announced");
    check(await s.frame.locator("#storycanvas-lms-status").getAttribute("role") === "status" && await s.frame.locator("#storycanvas-lms-status").getAttribute("aria-live") === "polite", "The status region is not a polite live region");
    await s.frame.getByRole("link", { name: "Third slide" }).click();
    check(await s.frame.evaluate(() => location.hash) === "#slide-3", "In-course navigation did not reach slide 3");
    check(names(await s.calls()).filter(n => n !== "LMSGetLastError").length === names(calls).filter(n => n !== "LMSGetLastError").length, "Navigation alone called the LMS");
    await button.focus(); await s.page.keyboard.press("Enter");
    await s.frame.locator("#storycanvas-lms-status").filter({ hasText: "finished" }).waitFor({ timeout: 3000 });
    calls = await s.calls();
    const lifecycle = names(calls).filter(n => ["LMSSetValue", "LMSCommit", "LMSFinish"].includes(n));
    check(lifecycle.join("|") === "LMSSetValue|LMSSetValue|LMSCommit|LMSFinish", "Completion did not run exit-clear, status, commit, finish in order: " + lifecycle.join("|"));
    check(sets(calls).join("|") === "cmi.core.exit=|cmi.core.lesson_status=completed", "Completion wrote unexpected values: " + sets(calls).join("|"));
    check(await button.isDisabled() && (await s.status()).includes("committed and the LMS session finished"), "Completion did not reach its stable finished state");
    await s.leave();
    check(names(await s.calls()).filter(n => n === "LMSFinish").length === 1, "Leaving after completion repeated LMSFinish");
    await s.page.close();
  }

  // 2. Incomplete session: leaving saves the current slide and suspend exit, commits and finishes, and never sets completion.
  {
    const s = await session();
    await s.frame.getByRole("link", { name: "Second slide" }).click();
    await s.leave();
    const calls = await s.calls();
    check(sets(calls).join("|") === 'cmi.suspend_data={"schema":"storycanvas-resume-v1","slide":2}|cmi.core.exit=suspend', "Page hide did not save slide 2 with a suspend exit: " + sets(calls).join("|"));
    check(!sets(calls).some(v => v.startsWith("cmi.core.lesson_status")), "Page hide set a completion status");
    const tail = names(calls).filter(n => ["LMSCommit", "LMSFinish"].includes(n));
    check(tail.join("|") === "LMSCommit|LMSFinish", "Page hide did not commit then finish exactly once: " + tail.join("|"));
    await s.page.close();
  }

  // 3. Resume: valid stored location restores by hash; invalid stored location is reported without navigation.
  {
    const s = await session({ values: { "cmi.suspend_data": '{"schema":"storycanvas-resume-v1","slide":2}' } });
    check(await s.frame.evaluate(() => location.hash) === "#slide-2" && (await s.status()).includes("restored"), "A valid stored location was not restored");
    await s.page.close();
    const bad = await session({ values: { "cmi.suspend_data": '{"schema":"storycanvas-resume-v1","slide":9}' } });
    check(await bad.frame.evaluate(() => location.hash) === "" && (await bad.status()).includes("outside this course") && await bad.frame.getByRole("button", { name: "Finish course" }).isEnabled(), "An out-of-range stored location navigated or blocked tracking");
    await bad.page.close();
  }

  // 4. Failed commit: diagnostics shown, no finish, retry succeeds with exactly one finish.
  {
    const s = await session({ commitFailures: 1 });
    const button = s.frame.getByRole("button", { name: "Finish course" });
    await button.click();
    await s.frame.locator("#storycanvas-lms-status").filter({ hasText: "could not be committed" }).waitFor({ timeout: 3000 });
    check((await s.status()).includes("General exception") && await button.isEnabled() && !names(await s.calls()).includes("LMSFinish"), "A failed commit did not report diagnostics, allow retry and withhold finish");
    await button.click();
    await s.frame.locator("#storycanvas-lms-status").filter({ hasText: "finished" }).waitFor({ timeout: 3000 });
    check(names(await s.calls()).filter(n => n === "LMSFinish").length === 1 && names(await s.calls()).filter(n => n === "LMSCommit").length === 2, "Retry after a failed commit did not commit again and finish once");
    await s.leave();
    check(names(await s.calls()).filter(n => n === "LMSFinish").length === 1, "Leaving after a retried completion repeated LMSFinish");
    await s.page.close();
  }

  // 5. Failed initialization: control stays disabled, nothing else is called, leaving does not finish.
  {
    const s = await session({ initResult: "false" });
    check(await s.frame.getByRole("button", { name: "Finish course" }).isDisabled() && (await s.status()).includes("could not initialize"), "A failed initialization left completion available");
    await s.leave();
    check(!names(await s.calls()).some(n => ["LMSSetValue", "LMSCommit", "LMSFinish"].includes(n)), "A failed initialization still wrote, committed or finished");
    await s.page.close();
  }

  // 6. No LMS API: the course still renders, tracking is reported unavailable, and no script error escapes.
  {
    const errors = [];
    const s = await session({ noApi: true });
    s.page.on("pageerror", error => errors.push(String(error)));
    check(await s.frame.getByRole("button", { name: "Finish course" }).isDisabled() && (await s.status()).includes("could not initialize")
      && await s.frame.getByRole("heading", { name: "Third slide" }).isVisible(), "Without an LMS API the course did not degrade to readable content");
    await s.leave();
    check(errors.length === 0, "Script errors without an LMS API: " + errors.join("; "));
    await s.page.close();
  }

  check(blocked.length === 0, "Requests left the synthetic origin: " + blocked.join(", "));
  console.log(JSON.stringify({ browser: "Chromium", output: path.basename(path.resolve(output)), assertions, networkRequestsOutsideHarness: blocked.length, status: "passed" }));
} catch (error) {
  console.log(JSON.stringify({ browser: "Chromium", assertions, status: "failed-or-blocked", detail: String(error && error.message || error).slice(0, 600) }));
  process.exitCode = 1;
} finally {
  await browser.close();
}
