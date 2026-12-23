// Web Share API for the invite button (NativeShare.cs). Returns 1 if the share sheet was
// opened, 0 if this browser can't share (desktop Firefox, insecure page...): then the text
// is copied instead so the button always does something.
// Unity runs button clicks a frame after the real click, still inside the browser's
// transient user activation window, which navigator.share requires.
mergeInto(LibraryManager.library, {
  ShareTextJs: function (titlePtr, textPtr, urlPtr) {
    var data = { title: UTF8ToString(titlePtr), text: UTF8ToString(textPtr) };
    function copy() {
      if (navigator.clipboard && navigator.clipboard.writeText) {
        navigator.clipboard.writeText(data.text).catch(function (err) {
          console.warn('[SharePlugin] clipboard failed:', err);
        });
      }
    }
    // url is already inside text: passing it again makes some apps paste it twice.
    if (navigator.share && (!navigator.canShare || navigator.canShare(data))) {
      navigator.share(data).catch(function (err) {
        // AbortError = the player closed the sheet: nothing to do.
        if (err && err.name !== 'AbortError') { console.warn('[SharePlugin] share failed:', err); copy(); }
      });
      return 1;
    }
    copy();
    return 0;
  }
});
