using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MageCast.EditorTools
{
    /// <summary>
    /// Does the same thing on one map after another, in play mode: opens each in training, waits for the
    /// player to stand in it, runs the job and waits while it is busy. Library/MapTour.txt says how far it is
    /// and ends with "finished".
    /// </summary>
    public static class MapTour
    {
        public const string ProgressPath = "Library/MapTour.txt";

        static readonly List<int> maps = new List<int>();
        static Action<string> job;
        static Func<bool> busy;
        static float wait;
        static int stage;

        public static bool Running { get { return maps.Count > 0; } }

        /// <summary><paramref name="which"/>: indices into NetSession.ArenaScenes.</summary>
        public static string Start(int[] which, Action<string> doThis, Func<bool> whileBusy)
        {
            if (!EditorApplication.isPlaying || NetSession.Instance == null) return "[Tour] enter play mode first";
            if (Running) return "[Tour] already under way";
            maps.AddRange(which);
            job = doThis;
            busy = whileBusy;
            stage = 0;
            wait = 0f;
            Say("starting");
            EditorApplication.update += Tick;
            return "[Tour] " + maps.Count + " maps";
        }

        static void Say(string what) { File.WriteAllText(ProgressPath, what + "\n"); }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || maps.Count == 0)
            {
                EditorApplication.update -= Tick;
                Say(maps.Count == 0 ? "finished" : "left play mode");
                maps.Clear();
                return;
            }
            if (Time.realtimeSinceStartup < wait) return;
            string scene = NetSession.ArenaScenes[maps[0]];
            switch (stage)
            {
                case 0:
                    if (NetSession.Instance.Current != NetSession.Mode.None) { NetSession.Instance.Leave(); wait = Time.realtimeSinceStartup + 2f; return; }
                    PlayerPrefs.SetInt("Arena", maps[0]);
                    NetSession.Instance.StartTraining(true);
                    Say(scene + ": opening");
                    wait = Time.realtimeSinceStartup + 2.5f;
                    stage = 1;
                    return;
                case 1:
                    if (PlayerNet.Local == null || SceneManager.GetActiveScene().name != scene) return;
                    Say(scene + ": working");
                    job(scene);
                    stage = 2;
                    return;
                default:
                    if (busy()) return;
                    maps.RemoveAt(0);
                    stage = 0;
                    return;
            }
        }
    }
}
