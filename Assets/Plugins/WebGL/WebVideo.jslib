// Lets more than one video play at a time in the web build.
//
// With linear colours Unity 2022.3 turns every frame of a video from sRGB to linear by drawing a square with it
// (JS_Video_UpdateToTexture in its Video.js). It leaves face culling as it finds it. For the first video of a frame that
// is off; the engine then draws that one with culling on and front faces clockwise, and the square of every further
// video, which runs the other way, is thrown away: the page of the help showed one moving clip and the rest black.
//
// This keeps Unity's function as it is, under another name, and puts one around it that switches culling off for the
// moment. Unity's libraries are read before a project's, so the later definition is the one that is built in.
if (!LibraryManager.library.JS_Video_UpdateToTexture)
  throw 'WebVideo.jslib: Unity has no JS_Video_UpdateToTexture any more. See whether several videos still play at once; if they do, delete this file.';

mergeInto(LibraryManager.library, {
  $webVideoUnityUpdate__deps: LibraryManager.library.JS_Video_UpdateToTexture__deps,
  $webVideoUnityUpdate: LibraryManager.library.JS_Video_UpdateToTexture,

  JS_Video_UpdateToTexture__proxy: 'sync',
  JS_Video_UpdateToTexture__sig: 'iiii',
  JS_Video_UpdateToTexture__deps: ['$webVideoUnityUpdate'],
  JS_Video_UpdateToTexture: function (video, tex, adjustToLinearspace) {
    var culling = GLctx.isEnabled(GLctx.CULL_FACE);
    if (culling) GLctx.disable(GLctx.CULL_FACE);
    var updated = webVideoUnityUpdate(video, tex, adjustToLinearspace);
    if (culling) GLctx.enable(GLctx.CULL_FACE);
    return updated;
  }
});
