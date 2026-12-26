mergeInto(LibraryManager.library, {
  SatTrakLockPointerOnClick: function (enabled) {
    window.lockPointerOnClick = !!enabled;
  },
  SatTrakHasPointer: function () {
    return document.pointerLockElement ? 1 : 0;
  },
});
