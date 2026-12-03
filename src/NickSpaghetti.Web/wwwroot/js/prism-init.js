"use strict";

if (window.Prism && window.Prism.plugins && window.Prism.plugins.autoloader) {
  window.Prism.plugins.autoloader.languages_path = "/js/prism/";
}

function highlightSwappedTarget(event) {
  if (!window.Prism) {
    return;
  }

  var target = event && event.detail && event.detail.target ? event.detail.target : event.target;
  if (target && target instanceof Element) {
    window.Prism.highlightAllUnder(target);
  }
}

document.addEventListener("htmx:after:swap", highlightSwappedTarget);
document.addEventListener("htmx:afterSwap", highlightSwappedTarget);
