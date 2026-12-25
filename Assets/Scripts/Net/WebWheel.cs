using UnityEngine;

namespace MageCast
{
    /// <summary>
    /// How far the wheel wants a page scrolled, in pixels. In the exe that is Unity's own step (three to a notch); in a
    /// browser Unity gives only the direction, so it is asked of the page (Plugins/WebGL/WebWheel.jslib).
    /// </summary>
    public static class WebWheel
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern float WebWheelTake();
#endif

        /// <summary>Forgets what was turned while nobody was scrolling.</summary>
        public static void Clear()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            WebWheelTake();
#endif
        }

        /// <summary>For an EventType.ScrollWheel event: pixels down (or up, when negative) since the last one.</summary>
        public static float Pixels(Event e)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return WebWheelTake();
#else
            return e.delta.y * 33f;
#endif
        }
    }
}
