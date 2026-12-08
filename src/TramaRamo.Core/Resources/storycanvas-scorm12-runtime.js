(function (host) {
  "use strict";

  var MAX_PARENT_DEPTH = 32;
  var MAX_SUSPEND_DATA_BYTES = 4096;
  var COMPLETION_VALUES = Object.freeze({
    "passed": true,
    "completed": true,
    "failed": true,
    "incomplete": true,
    "browsed": true,
    "not attempted": true
  });
  var REQUIRED_METHODS = Object.freeze([
    "LMSInitialize",
    "LMSFinish",
    "LMSGetValue",
    "LMSSetValue",
    "LMSCommit",
    "LMSGetLastError",
    "LMSGetErrorString",
    "LMSGetDiagnostic"
  ]);
  var api = null;
  var initialized = false;
  var finished = false;
  var dirty = false;
  var committed = false;

  function outcome(ok, code, message, value) {
    var answer = { ok: ok, code: code, message: message };
    if (arguments.length === 4) answer.value = value;
    return Object.freeze(answer);
  }

  function failure(code, message) {
    return outcome(false, code, message);
  }

  function isTrue(value) {
    return value === true || value === "true";
  }

  function inspectWindowChain(start) {
    var current = start;
    var depth;
    for (depth = 0; depth < MAX_PARENT_DEPTH && current; depth += 1) {
      try {
        if (current.API) return current.API;
      } catch (_) {
        return null;
      }
      try {
        if (!current.parent || current.parent === current) return null;
        current = current.parent;
      } catch (_) {
        return null;
      }
    }
    return null;
  }

  function findApi() {
    var found = inspectWindowChain(host);
    var opener = null;
    if (found) return found;
    try {
      opener = host.opener;
    } catch (_) {
      opener = null;
    }
    return inspectWindowChain(opener);
  }

  function validateApi(candidate) {
    var index;
    if (!candidate) return false;
    for (index = 0; index < REQUIRED_METHODS.length; index += 1) {
      if (typeof candidate[REQUIRED_METHODS[index]] !== "function") return false;
    }
    return true;
  }

  function lmsError(fallback) {
    var code = "STORYCANVAS_LMS_FAILURE";
    var message = fallback;
    try {
      code = String(api.LMSGetLastError());
      if (code !== "0") {
        var description = String(api.LMSGetErrorString(code));
        if (description) message += " LMS error " + code + ": " + description;
      }
    } catch (_) {
      code = "STORYCANVAS_LMS_DIAGNOSTIC_FAILURE";
    }
    return failure(code, message);
  }

  function requireActive() {
    if (!initialized) return failure("STORYCANVAS_NOT_INITIALIZED", "Initialize the SCORM session first.");
    if (finished) return failure("STORYCANVAS_FINISHED", "The SCORM session has already finished.");
    return null;
  }

  function setValue(name, value) {
    var inactive = requireActive();
    var result;
    if (inactive) return inactive;
    try {
      result = api.LMSSetValue(name, value);
    } catch (_) {
      return failure("STORYCANVAS_LMS_EXCEPTION", "The LMS threw while setting " + name + ".");
    }
    if (!isTrue(result)) return lmsError("The LMS rejected " + name + ".");
    dirty = true;
    committed = false;
    return outcome(true, "0", name + " was accepted.");
  }

  function utf8Length(value) {
    var bytes = 0;
    var index;
    var code;
    var next;
    for (index = 0; index < value.length; index += 1) {
      code = value.charCodeAt(index);
      if (code < 0x80) bytes += 1;
      else if (code < 0x800) bytes += 2;
      else if (code >= 0xD800 && code <= 0xDBFF) {
        if (index + 1 >= value.length) return -1;
        next = value.charCodeAt(index + 1);
        if (next < 0xDC00 || next > 0xDFFF) return -1;
        bytes += 4;
        index += 1;
      } else if (code >= 0xDC00 && code <= 0xDFFF) return -1;
      else bytes += 3;
      if (bytes > MAX_SUSPEND_DATA_BYTES) return bytes;
    }
    return bytes;
  }

  function scoreText(value) {
    var text;
    if (typeof value !== "number" || !Number.isFinite(value) || value < 0 || value > 100) return null;
    if (Object.is(value, -0)) value = 0;
    text = String(value);
    if (!/^(?:0|[1-9][0-9]?|100)(?:\.[0-9]{1,4})?$/.test(text)) return null;
    return text;
  }

  function initialize() {
    var candidate;
    var result;
    if (finished) return failure("STORYCANVAS_FINISHED", "The SCORM session has already finished.");
    if (initialized) return outcome(true, "0", "The SCORM session is already initialized.");
    candidate = findApi();
    if (!validateApi(candidate)) return failure("STORYCANVAS_API_NOT_FOUND", "A complete SCORM 1.2 LMS API was not found within the bounded parent/opener search.");
    api = candidate;
    try {
      result = api.LMSInitialize("");
    } catch (_) {
      api = null;
      return failure("STORYCANVAS_LMS_EXCEPTION", "The LMS threw while initializing the SCORM session.");
    }
    if (!isTrue(result)) {
      result = lmsError("The LMS rejected SCORM initialization.");
      api = null;
      return result;
    }
    initialized = true;
    return outcome(true, "0", "The SCORM session initialized.");
  }

  function setCompletion(value) {
    if (typeof value !== "string" || !COMPLETION_VALUES[value]) {
      return failure("STORYCANVAS_INVALID_COMPLETION", "Use one exact SCORM 1.2 lesson-status value.");
    }
    return setValue("cmi.core.lesson_status", value);
  }

  function setScore(raw, minimum, maximum) {
    var rawText = scoreText(raw);
    var minimumText = scoreText(minimum);
    var maximumText = scoreText(maximum);
    var result;
    if (rawText === null || minimumText === null || maximumText === null || minimum > raw || raw > maximum) {
      return failure("STORYCANVAS_INVALID_SCORE", "Use finite 0 through 100 scores with minimum <= raw <= maximum and at most four decimal places.");
    }
    result = setValue("cmi.core.score.min", minimumText);
    if (!result.ok) return result;
    result = setValue("cmi.core.score.max", maximumText);
    if (!result.ok) return result;
    return setValue("cmi.core.score.raw", rawText);
  }

  function readSuspendData() {
    var inactive = requireActive();
    var value;
    var code;
    if (inactive) return inactive;
    try {
      value = String(api.LMSGetValue("cmi.suspend_data"));
      code = String(api.LMSGetLastError());
    } catch (_) {
      return failure("STORYCANVAS_LMS_EXCEPTION", "The LMS threw while reading cmi.suspend_data.");
    }
    if (code !== "0") return lmsError("The LMS rejected the cmi.suspend_data read.");
    if (utf8Length(value) > MAX_SUSPEND_DATA_BYTES || utf8Length(value) < 0) {
      return failure("STORYCANVAS_INVALID_SUSPEND_DATA", "The LMS returned invalid or oversized suspend data.");
    }
    return outcome(true, "0", "Suspend data was read.", value);
  }

  function writeSuspendData(value) {
    var length;
    if (typeof value !== "string") return failure("STORYCANVAS_INVALID_SUSPEND_DATA", "Suspend data must be a string.");
    length = utf8Length(value);
    if (length < 0 || length > MAX_SUSPEND_DATA_BYTES) {
      return failure("STORYCANVAS_INVALID_SUSPEND_DATA", "Suspend data must be valid Unicode no larger than 4096 UTF-8 bytes.");
    }
    return setValue("cmi.suspend_data", value);
  }

  function setExit(value) {
    if (value !== "" && value !== "suspend") {
      return failure("STORYCANVAS_INVALID_EXIT", "Only an empty or suspend SCORM 1.2 exit value is supported.");
    }
    return setValue("cmi.core.exit", value);
  }

  function writeResumeState(value) {
    var result = writeSuspendData(value);
    if (!result.ok) return result;
    return setExit("suspend");
  }

  function clearResumeExit() {
    return setExit("");
  }

  function commit() {
    var inactive = requireActive();
    var result;
    if (inactive) return inactive;
    try {
      result = api.LMSCommit("");
    } catch (_) {
      return failure("STORYCANVAS_LMS_EXCEPTION", "The LMS threw while committing the SCORM session.");
    }
    if (!isTrue(result)) return lmsError("The LMS rejected the SCORM commit.");
    dirty = false;
    committed = true;
    return outcome(true, "0", "The SCORM session committed.");
  }

  function finish() {
    var inactive = requireActive();
    var result;
    if (inactive) return inactive;
    if (dirty) return failure("STORYCANVAS_COMMIT_REQUIRED", "Commit accepted learner data before finishing the SCORM session.");
    try {
      result = api.LMSFinish("");
    } catch (_) {
      return failure("STORYCANVAS_LMS_EXCEPTION", "The LMS threw while finishing the SCORM session.");
    }
    if (!isTrue(result)) return lmsError("The LMS rejected SCORM finish.");
    finished = true;
    return outcome(true, "0", "The SCORM session finished.");
  }

  function state() {
    return Object.freeze({
      initialized: initialized,
      finished: finished,
      dirty: dirty,
      committed: committed
    });
  }

  host.StoryCanvasScorm12 = Object.freeze({
    initialize: initialize,
    setCompletion: setCompletion,
    setScore: setScore,
    readSuspendData: readSuspendData,
    writeSuspendData: writeSuspendData,
    writeResumeState: writeResumeState,
    clearResumeExit: clearResumeExit,
    commit: commit,
    finish: finish,
    state: state
  });
}(window));
