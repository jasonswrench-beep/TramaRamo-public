import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import vm from "node:vm";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const resource = path.resolve(here, "../../src/TramaRamo.Core/Resources/storycanvas-scorm12-location.js");
const source = fs.readFileSync(resource, "utf8");

function load(count = 3, ids = null) {
  const slides = Array.from({ length: count }, (_, index) => ({ id: ids?.[index] ?? `slide-${index + 1}` }));
  const document = { querySelectorAll(selector) { assert.equal(selector, "section.slide-section"); return slides; } };
  const window = {};
  vm.runInContext(source, vm.createContext({ window, Object, Number, JSON }), { filename: resource, timeout: 1000 });
  return { model: window.StoryCanvasScorm12Location, document };
}

let assertions = 0;
function check(value, message) { assertions += 1; assert.ok(value, message); }

{
  const { model, document } = load();
  const location = { hash: "" };
  const first = model.capture(document, location);
  check(first.ok && first.value === '{"schema":"storycanvas-resume-v1","slide":1}', "empty hash did not capture the first slide deterministically");
  location.hash = "#slide-3";
  const third = model.capture(document, location);
  check(third.ok && third.value.endsWith('"slide":3}'), "valid current slide was not captured");
  const target = { hash: "#slide-1" };
  const restored = model.restore(document, target, third.value);
  check(restored.ok && restored.value === 3 && target.hash === "#slide-3", "valid stored location was not restored");
  check(Object.isFrozen(first) && Object.isFrozen(model), "location results or API are mutable");
}

for (const hash of ["#slide-0", "#slide-4", "#slide-01", "#other", "slide-2"]) {
  const { model, document } = load();
  check(!model.capture(document, { hash }).ok, `invalid hash ${hash} was captured`);
}

for (const stored of [
  "", "not-json", "null", "[]", '{"schema":"wrong","slide":2}',
  '{"schema":"storycanvas-resume-v1","slide":0}', '{"schema":"storycanvas-resume-v1","slide":4}',
  '{"schema":"storycanvas-resume-v1","slide":2,"extra":1}', '{"slide":2,"schema":"storycanvas-resume-v1","schema":"duplicate"}',
  '{ "schema":"storycanvas-resume-v1","slide":2}'
]) {
  const { model, document } = load();
  const location = { hash: "#slide-1" };
  check(!model.restore(document, location, stored).ok && location.hash === "#slide-1", "invalid stored location changed the page: " + stored);
}

{
  const malformed = load(3, ["slide-1", "slide-3", "slide-2"]);
  check(!malformed.model.capture(malformed.document, { hash: "#slide-1" }).ok, "noncontiguous source slide ids were accepted");
  const empty = load(0);
  check(!empty.model.capture(empty.document, { hash: "" }).ok, "empty source slide inventory was accepted");
  const oversized = load(257);
  check(!oversized.model.capture(oversized.document, { hash: "#slide-1" }).ok, "oversized source slide inventory was accepted");
}

console.log(JSON.stringify({ assertions, status: "passed", resource: path.relative(process.cwd(), resource) }));
