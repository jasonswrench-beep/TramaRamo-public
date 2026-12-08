(function (global, document) {
  "use strict";

  var MAX_SLIDES = 256;

  function initialize() {
    var previous = document.getElementById("storycanvas-player-previous");
    var next = document.getElementById("storycanvas-player-next");
    var position = document.getElementById("storycanvas-player-position");
    var sections = Array.prototype.slice.call(document.querySelectorAll(".slide-section"));
    var links = Array.prototype.slice.call(document.querySelectorAll('nav[aria-label="Slide navigation"] a[href^="#slide-"]'));
    if (!previous || !next || !position || sections.length < 1 || sections.length > MAX_SLIDES || links.length !== sections.length) {
      if (position) position.textContent = "Interactive slide navigation is unavailable; all course sections remain visible.";
      return null;
    }
    for (var index = 0; index < sections.length; index += 1) {
      if (sections[index].id !== "slide-" + (index + 1) || links[index].getAttribute("href") !== "#slide-" + (index + 1)) {
        position.textContent = "Interactive slide navigation is unavailable; all course sections remain visible.";
        return null;
      }
    }

    var current = 0;
    function show(requested, focusHeading) {
      if (!Number.isInteger(requested) || requested < 0 || requested >= sections.length) return false;
      current = requested;
      sections.forEach(function (section, itemIndex) { section.hidden = itemIndex !== current; });
      links.forEach(function (link, itemIndex) {
        if (itemIndex === current) link.setAttribute("aria-current", "page");
        else link.removeAttribute("aria-current");
      });
      previous.disabled = current === 0;
      next.disabled = current === sections.length - 1;
      var heading = sections[current].querySelector("h2");
      var title = heading ? heading.textContent : "Untitled slide";
      position.textContent = "Slide " + (current + 1) + " of " + sections.length + ": " + title;
      if (focusHeading && heading) {
        heading.setAttribute("tabindex", "-1");
        heading.focus();
      }
      return true;
    }

    previous.addEventListener("click", function () { show(current - 1, true); });
    next.addEventListener("click", function () { show(current + 1, true); });
    links.forEach(function (link, linkIndex) {
      link.addEventListener("click", function (event) {
        event.preventDefault();
        show(linkIndex, true);
      });
    });
    function fragmentIndex() {
      var match = /^#slide-([1-9][0-9]*)$/.exec(global.location && global.location.hash ? global.location.hash : "");
      return match ? Number(match[1]) - 1 : -1;
    }
    var initial = fragmentIndex();
    show(initial >= 0 && initial < sections.length ? initial : 0, false);
    // Follow #slide-N changes made after load (address bar, in-content links, Back/Forward); invalid fragments are ignored.
    if (typeof global.addEventListener === "function") {
      global.addEventListener("hashchange", function () {
        var requested = fragmentIndex();
        if (requested !== current) show(requested, true);
      });
    }
    var api = Object.freeze({
      goTo: function (oneBasedSlideNumber) { return show(oneBasedSlideNumber - 1, true); },
      state: function () { return Object.freeze({ slide: current + 1, count: sections.length }); }
    });
    global.StoryCanvasAccessiblePlayer = api;
    return api;
  }

  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", initialize, { once: true });
  else initialize();
}(window, document));
