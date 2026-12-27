mergeInto(LibraryManager.library, {
  $SatTrakGestures: {
    installed: false,
    panX: 0,
    panY: 0,
    scale: 1,
    wheel: 0,
    trackpad: false,
    last: 0,
    pinch: 1,

    onWheel: function (e) {
      var g = SatTrakGestures;
      e.preventDefault();

      if (e.ctrlKey) {
        g.scale *= Math.exp(Math.max(-25, Math.min(25, e.deltaY)) * 0.012);
        return;
      }

      var lines = e.deltaMode !== 0;
      var raw = Math.abs(e.wheelDeltaY || 0);
      var macSteps = Math.abs(e.deltaY) / 4.000244140625;
      var notched = lines || e.altKey || (e.deltaX === 0 && e.deltaY !== 0 &&
        ((raw >= 120 && raw % 120 === 0) || Math.abs(macSteps - Math.round(macSteps)) < 1e-6));
      var now = performance.now();
      if (now - g.last > 250 || e.altKey) g.trackpad = !notched;
      else if (!notched) g.trackpad = true;
      g.last = now;

      if (g.trackpad) {
        g.panX -= e.deltaX;
        g.panY += e.deltaY;
      } else if (e.deltaY !== 0) {
        g.wheel -= Math.sign(e.deltaY) * Math.max(1, Math.min(3, raw >= 120 ? raw / 120 : 1)) * (e.altKey ? 0.25 : 1);
      }
    },

    install: function () {
      var g = SatTrakGestures;
      var canvas = Module["canvas"];
      g.installed = true;
      canvas.addEventListener("wheel", g.onWheel, { passive: false, capture: true });

      if (!("GestureEvent" in window) || navigator.maxTouchPoints > 0) return;
      canvas.addEventListener("gesturestart", function (e) {
        e.preventDefault();
        g.pinch = 1;
      });
      canvas.addEventListener("gesturechange", function (e) {
        e.preventDefault();
        g.scale *= g.pinch / e.scale;
        g.pinch = e.scale;
      });
      canvas.addEventListener("gestureend", function (e) {
        e.preventDefault();
      });
    },
  },

  SatTrakReadGestures__deps: ["$SatTrakGestures"],
  SatTrakReadGestures: function (target) {
    var g = SatTrakGestures;
    if (!g.installed) g.install();

    var height = Module["canvas"].clientHeight || 1;
    HEAPF32[target >> 2] = g.panX / height;
    HEAPF32[(target >> 2) + 1] = g.panY / height;
    HEAPF32[(target >> 2) + 2] = g.scale;
    HEAPF32[(target >> 2) + 3] = g.wheel;
    g.panX = g.panY = g.wheel = 0;
    g.scale = 1;
  },
});
