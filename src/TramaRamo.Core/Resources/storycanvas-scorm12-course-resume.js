(function (host, document) {
  "use strict";

  var runtime = null;
  var locationModel = null;
  var finishControl = null;
  var statusRegion = null;
  var ending = false;

  function show(message) { if (statusRegion) statusRegion.textContent = message; }
  function detail(prefix, result) { return prefix + (result && result.message ? " " + result.message : ""); }

  function initialize() {
    finishControl = document.getElementById("storycanvas-finish-course");
    statusRegion = document.getElementById("storycanvas-lms-status");
    runtime = host.StoryCanvasScorm12;
    locationModel = host.StoryCanvasScorm12Location;
    if (!finishControl || !statusRegion || !runtime || !locationModel) {
      if (finishControl) finishControl.disabled = true;
      show("Course tracking and resume are unavailable because required local controls were not found.");
      return;
    }
    var result = runtime.initialize();
    if (!result.ok) {
      finishControl.disabled = true;
      show(detail("Course tracking could not initialize.", result));
      return;
    }
    var stored = runtime.readSuspendData();
    var restored = null;
    if (stored.ok && stored.value) restored = locationModel.restore(document, host.location, stored.value);
    finishControl.disabled = false;
    finishControl.addEventListener("click", finishCourse);
    if (!stored.ok) show(detail("Course tracking is ready, but stored location could not be read.", stored));
    else if (stored.value && (!restored || !restored.ok)) show("Course tracking is ready, but stored location was outside this course.");
    else if (restored && restored.ok) show("Course tracking is ready and the stored slide location was restored.");
    else show("Course tracking is ready. Your current slide location will be saved when you leave.");
  }

  function finishCourse() {
    var result;
    if (!runtime || ending || runtime.state().finished) return;
    ending = true;
    finishControl.disabled = true;
    result = runtime.clearResumeExit();
    if (!result.ok) return allowRetry(detail("Resume state could not be cleared.", result));
    result = runtime.setCompletion("completed");
    if (!result.ok) return allowRetry(detail("Completion was not accepted.", result));
    result = runtime.commit();
    if (!result.ok) return allowRetry(detail("Completion could not be committed.", result));
    result = runtime.finish();
    if (!result.ok) return allowRetry(detail("The LMS session could not finish.", result));
    ending = false;
    show("Course completion was committed and the LMS session finished.");
  }

  function allowRetry(message) {
    ending = false;
    if (finishControl && runtime && !runtime.state().finished) finishControl.disabled = false;
    show(message);
  }

  function saveAndFinishIncompleteSession() {
    var state;
    var captured;
    var result;
    if (!runtime || !locationModel) return;
    state = runtime.state();
    if (!state.initialized || state.finished || ending) return;
    ending = true;
    captured = locationModel.capture(document, host.location);
    if (captured.ok) {
      result = runtime.writeResumeState(captured.value);
      if (!result.ok) { ending = false; return; }
    }
    state = runtime.state();
    if (state.dirty) {
      result = runtime.commit();
      if (!result.ok) { ending = false; return; }
    }
    runtime.finish();
    ending = false;
  }

  host.addEventListener("pagehide", saveAndFinishIncompleteSession);
  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", initialize, { once: true });
  else initialize();
}(window, document));
