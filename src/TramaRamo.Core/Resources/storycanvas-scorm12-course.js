(function (host, document) {
  "use strict";

  var runtime = null;
  var finishControl = null;
  var statusRegion = null;
  var ending = false;

  function show(message) {
    if (statusRegion) statusRegion.textContent = message;
  }

  function messageFor(prefix, result) {
    return prefix + (result && result.message ? " " + result.message : "");
  }

  function initialize() {
    finishControl = document.getElementById("storycanvas-finish-course");
    statusRegion = document.getElementById("storycanvas-lms-status");
    runtime = host.StoryCanvasScorm12;
    if (!finishControl || !statusRegion || !runtime) {
      if (finishControl) finishControl.disabled = true;
      show("Course tracking is unavailable because the required local controls were not found.");
      return;
    }
    var result = runtime.initialize();
    if (!result.ok) {
      finishControl.disabled = true;
      show(messageFor("Course tracking could not initialize.", result));
      return;
    }
    finishControl.disabled = false;
    finishControl.addEventListener("click", finishCourse);
    show("Course tracking is ready. Completion is reported only when you choose Finish course.");
  }

  function finishCourse() {
    var result;
    if (!runtime || ending || runtime.state().finished) return;
    ending = true;
    finishControl.disabled = true;
    result = runtime.setCompletion("completed");
    if (!result.ok) return allowRetry(messageFor("Completion was not accepted.", result));
    result = runtime.commit();
    if (!result.ok) return allowRetry(messageFor("Completion could not be committed.", result));
    result = runtime.finish();
    if (!result.ok) return allowRetry(messageFor("The LMS session could not finish.", result));
    ending = false;
    show("Course completion was committed and the LMS session finished.");
  }

  function allowRetry(message) {
    ending = false;
    if (finishControl && runtime && !runtime.state().finished) finishControl.disabled = false;
    show(message);
  }

  function finishIncompleteSession() {
    var state;
    var result;
    if (!runtime) return;
    state = runtime.state();
    if (!state.initialized || state.finished || ending) return;
    ending = true;
    if (state.dirty) {
      result = runtime.commit();
      if (!result.ok) { ending = false; return; }
    }
    runtime.finish();
    ending = false;
  }

  host.addEventListener("pagehide", finishIncompleteSession);
  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", initialize, { once: true });
  else initialize();
}(window, document));
