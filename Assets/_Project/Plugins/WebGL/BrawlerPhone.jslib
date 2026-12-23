// The notch and the home bar of a phone, as a part of the page: 0 left, 1 top, 2 right, 3 bottom.
mergeInto(LibraryManager.library, {
  BrawlerSafeInset: function (side) {
    var probe = document.getElementById("safe-area-probe");
    if (!probe) {
      probe = document.createElement("div");
      probe.id = "safe-area-probe";
      probe.style.cssText = "position:fixed;visibility:hidden;pointer-events:none;" +
        "padding:env(safe-area-inset-top) env(safe-area-inset-right) env(safe-area-inset-bottom) env(safe-area-inset-left)";
      document.body.appendChild(probe);
    }
    var style = getComputedStyle(probe);
    var pixels = parseFloat([style.paddingLeft, style.paddingTop, style.paddingRight, style.paddingBottom][side]) || 0;
    return pixels / Math.max(1, side % 2 ? window.innerHeight : window.innerWidth);
  }
});
