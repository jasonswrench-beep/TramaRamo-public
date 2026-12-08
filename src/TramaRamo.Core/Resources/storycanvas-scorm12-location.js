(function (host) {
  "use strict";

  function result(ok, message, value) {
    var answer = { ok: ok, message: message };
    if (arguments.length === 3) answer.value = value;
    return Object.freeze(answer);
  }

  function slideCount(document) {
    var slides = document.querySelectorAll("section.slide-section");
    var index;
    if (!slides || slides.length < 1 || slides.length > 256) return 0;
    for (index = 0; index < slides.length; index += 1) {
      if (slides[index].id !== "slide-" + (index + 1)) return 0;
    }
    return slides.length;
  }

  function currentSlide(location, count) {
    var match;
    if (!location || typeof location.hash !== "string") return 0;
    if (location.hash === "") return 1;
    match = /^#slide-([1-9][0-9]*)$/.exec(location.hash);
    if (!match) return 0;
    var slide = Number(match[1]);
    return Number.isInteger(slide) && slide <= count ? slide : 0;
  }

  function capture(document, location) {
    var count = slideCount(document);
    var slide = currentSlide(location, count);
    if (!count || !slide) return result(false, "The current static slide location is outside the closed resume boundary.");
    return result(true, "The current static slide location was captured.",
      JSON.stringify({ schema: "storycanvas-resume-v1", slide: slide }));
  }

  function restore(document, location, value) {
    var count = slideCount(document);
    var parsed;
    var keys;
    if (!count || !location || typeof value !== "string" || value.length < 1 || value.length > 256) {
      return result(false, "The stored static slide location is unavailable or invalid.");
    }
    try { parsed = JSON.parse(value); }
    catch (_) { return result(false, "The stored static slide location is not valid JSON."); }
    if (!parsed || Object.getPrototypeOf(parsed) !== Object.prototype) return result(false, "The stored static slide location is not a record.");
    keys = Object.keys(parsed).sort();
    if (keys.length !== 2 || keys[0] !== "schema" || keys[1] !== "slide"
      || parsed.schema !== "storycanvas-resume-v1" || !Number.isInteger(parsed.slide)
      || parsed.slide < 1 || parsed.slide > count || JSON.stringify(parsed) !== value) {
      return result(false, "The stored static slide location is outside the closed resume schema or slide range.");
    }
    location.hash = "#slide-" + parsed.slide;
    return result(true, "The stored static slide location was restored.", parsed.slide);
  }

  host.StoryCanvasScorm12Location = Object.freeze({ capture: capture, restore: restore });
}(window));
