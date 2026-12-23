using UnityEngine;

namespace MageCast
{
    /// <summary>
    /// The call that keeps Plugins/WebGL/WebDynCaller.jslib in a web build. Without it Unity Wire's socket
    /// throws "getDynCaller is not defined" on the page whenever it opens, hears something or closes
    /// (the why is in the .jslib).
    /// </summary>
    public static class WebDynCaller
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern void WebKeepDynCaller();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Keep()
        {
            WebKeepDynCaller();
        }
#endif
    }
}
