// Keeps getDynCaller in the web build.
//
// Unity Wire (com.unity.services.wire, which Lobby brings along) opens a socket as soon as the player is
// signed in and calls back into C# with the old one-argument makeDynCall. On Unity 2022's Emscripten that
// is written out as getDynCaller(sig, ptr)(...), a helper the build only keeps when some library function
// names it as a dependency. Wire's does not, so every open, message and close of its socket threw
// "ReferenceError: getDynCaller is not defined", which the page shows as a dialog.
//
// WebKeepDynCaller does nothing itself. It is called once from WebDynCaller.cs so that it is linked, and
// its dependency brings the helper in.
mergeInto(LibraryManager.library, {
  WebKeepDynCaller__deps: ['$getDynCaller'],
  WebKeepDynCaller: function () {}
});
