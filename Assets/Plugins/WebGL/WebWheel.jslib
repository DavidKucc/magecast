// How far the mouse wheel, or two fingers on a touchpad, really asked to scroll.
//
// Unity tells the game only "one step up" or "one step down" for every wheel event of the page, whatever its size: a
// long page crawled by 20 pixels a notch, and a touchpad, which sends dozens of small ones, moved it just the same.
mergeInto(LibraryManager.library, {
  $webWheel: { asked: 0, listening: false },

  // the pixels of the screen since the last call; listens from the first one on
  WebWheelTake__deps: ['$webWheel'],
  WebWheelTake: function () {
    if (!webWheel.listening) {
      webWheel.listening = true;
      window.addEventListener('wheel', function (e) {
        // in pixels already, or in lines (Firefox), or in pages
        var unit = e.deltaMode === 1 ? 33 : e.deltaMode === 2 ? window.innerHeight : 1;
        webWheel.asked += e.deltaY * unit * (window.devicePixelRatio || 1);
      }, { capture: true, passive: true });
    }
    var asked = webWheel.asked;
    webWheel.asked = 0;
    return asked;
  }
});
