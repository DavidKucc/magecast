using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using MageCast.Combat;
using MageCast.Gestures;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace MageCast.EditorTools
{
    /// <summary>
    /// The three tricks with a rune over a real network: runes left hanging, a spell in the hand swallowing its own
    /// element, a baited interrupt. The editor hosts; a web build in a browser is the guest and plays with its own
    /// mouse, scripted from here. The other side of every trick is a bot of the host's with its brain switched off.
    ///
    ///   1. build the web, serve Builds/Web, host from the main menu, NetRunesAudit.Prepare()
    ///   2. open /?join=CODE and at once run  import('/_guest.js')  in the page (it runs it at 60 fps even when
    ///      hidden, and answers for the mouse being locked, which a browser pane cannot do)
    ///   3. add a bot, start the match, NetRunesAudit.Start(); the report is in Library/NetRunesAudit.txt
    ///
    /// The orders go through Builds/Web/_guest.json. Both files are deleted at the end: Builds/Web is what is published.
    /// </summary>
    public static class NetRunesAudit
    {
        const string ReportPath = "Library/NetRunesAudit.txt";
        const string Script = "Builds/Web/_guest.js", Orders = "Builds/Web/_guest.json";

        const byte Fire = GestureCaster.FireId, Ice = GestureCaster.IceId, Lightning = GestureCaster.LightningId, Air = GestureCaster.AirId;

        const string Page = @"
let q=[],id=0;
window.requestAnimationFrame=f=>{q.push([++id,f]);return id};
window.cancelAnimationFrame=i=>{q=q.filter(x=>x[0]!==i)};
const w=new Worker(URL.createObjectURL(new Blob([""let next=performance.now(),b=1000/60;function t(){const n=performance.now();if(n>=next){next=Math.max(next+b,n-b);postMessage(0)}setTimeout(t,Math.max(0,next-performance.now()))}t()""],{type:'text/javascript'})));
w.onmessage=()=>{const now=performance.now();const r=q;q=[];for(const [,f] of r){try{f(now)}catch(e){console.error(e)}}};
const canvas=()=>document.querySelector('canvas');
Object.defineProperty(document,'pointerLockElement',{configurable:true,get:canvas});
const frame=()=>new Promise(r=>requestAnimationFrame(r));
const wait=async ms=>{const t=performance.now();while(performance.now()-t<ms)await frame()};
let held=0;
const mouse=(type,button,mx,my)=>{const c=canvas(),b=c.getBoundingClientRect();const o={bubbles:true,cancelable:true,view:window,button,buttons:held,clientX:b.left+b.width/2,clientY:b.top+b.height/2,movementX:mx||0,movementY:my||0};c.dispatchEvent(new MouseEvent(type,o))};
const down=b=>{held|=b===2?2:1;mouse('mousedown',b)}, up=b=>{held&=~(b===2?2:1);mouse('mouseup',b)};
const move=async(x,y,n)=>{let px=0,py=0;for(let i=1;i<=n;i++){const tx=Math.round(x*i/n),ty=Math.round(y*i/n);mouse('mousemove',0,tx-px,ty-py);px=tx;py=ty;await frame()}};
let last=0;window.__log=[];
(async()=>{for(;;){for(let i=0;i<4;i++)await frame();let o;
 try{const r=await fetch('/_guest.json?'+performance.now(),{cache:'no-store'});if(!r.ok)continue;o=await r.json()}catch(e){continue}
 if(o.n===last)continue;last=o.n;window.__log.push(o);
 for(const a of o.acts){
  if(a[0]==='down')down(a[1]);else if(a[0]==='up')up(a[1]);
  else if(a[0]==='click'){down(a[1]);await wait(60);up(a[1]);await frame()}
  else if(a[0]==='move')await move(a[1],a[2],a[3]);else if(a[0]==='wait')await wait(a[1])}
}})();
";

        // ---------------------------------------------------------------- running it

        static readonly Stack<IEnumerator> running = new Stack<IEnumerator>();
        static readonly StringBuilder log = new StringBuilder();
        static int order, passed, failed, lastFrame;
        static double began;

        static PlayerNet guest, foe;
        static Vector3 place, ahead;
        static float yaw;

        public static bool Running { get { return running.Count > 0; } }

        /// <summary>Puts the page's script where the page can load it. Before the guest is opened.</summary>
        public static string Prepare()
        {
            order = 0;
            File.WriteAllText(Script, Page);
            File.WriteAllText(Orders, "{\"n\":0,\"acts\":[]}");
            return "[NetRunes] " + Script + " is there";
        }

        public static string Start()
        {
            if (Running) return "[NetRunes] already under way";
            if (!Application.isPlaying || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return "[NetRunes] host a game first";
            guest = foe = null;
            foreach (PlayerNet p in PlayerNet.All)
                if (p.IsBot) foe = p; else if (p.IsRemote) guest = p;
            if (guest == null || foe == null) return "[NetRunes] needs a guest and a bot in the arena";
            log.Length = 0;
            passed = failed = 0;
            began = EditorApplication.timeSinceStartup;
            running.Push(All());
            EditorApplication.update += Tick;
            Say("running");
            return "[NetRunes] started";
        }

        static void Tick()
        {
            if (!Application.isPlaying || guest == null || !guest.IsSpawned) { Finish("STOPPED: the guest or the game is gone"); return; }
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            try
            {
                while (running.Count > 0)
                {
                    IEnumerator top = running.Peek();
                    if (!top.MoveNext()) { running.Pop(); continue; }
                    IEnumerator inner = top.Current as IEnumerator;
                    if (inner == null) return;          // a frame
                    running.Push(inner);
                }
                Finish("done");
            }
            catch (Exception e) { Finish("STOPPED: " + e); }
        }

        static void Finish(string how)
        {
            EditorApplication.update -= Tick;
            running.Clear();
            Say("[NetRunes] " + how + ": " + passed + " ok, " + failed + " FAIL, in " + (EditorApplication.timeSinceStartup - began).ToString("0") + " s");
            File.Delete(Script);
            File.Delete(Orders);
            Debug.Log("[NetRunes] " + how + ", " + passed + " ok, " + failed + " FAIL");
        }

        static void Say(string head) { File.WriteAllText(ReportPath, head + "\n" + log); }

        static void Check(string what, string wanted, string got, bool ok)
        {
            if (ok) passed++; else failed++;
            log.AppendLine("  " + (ok ? "ok    " : "FAIL  ") + what + ": " + got + (ok ? "" : "   (wanted: " + wanted + ")"));
            Say("running");
        }

        static string N(float v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

        static IEnumerator Seconds(float s) { float t = Time.time + s; while (Time.time < t) yield return null; }

        static bool came;
        /// <summary>Until it is so; <see cref="came"/> says whether it was, in the time given.</summary>
        static IEnumerator Until(Func<bool> so, float atMost)
        {
            float t = Time.time + atMost;
            while (!(came = so()) && Time.time < t) yield return null;
        }

        // ---------------------------------------------------------------- the guest's hands

        static readonly List<string> acts = new List<string>();
        static void Act(string name, params float[] values)
        {
            var s = new StringBuilder("[\"" + name + "\"");
            foreach (float v in values) s.Append(",").Append(v.ToString("0.##", CultureInfo.InvariantCulture));
            acts.Add(s.Append("]").ToString());
        }

        /// <summary>Gives the guest everything said since the last time, to be done in this order.</summary>
        static void Give()
        {
            // half of it read is no JSON, and the page asks again; the server holds the file for a moment each time
            string text = "{\"n\":" + ++order + ",\"acts\":[" + string.Join(",", acts) + "]}";
            for (int k = 0; ; k++)
            {
                try { File.WriteAllText(Orders, text); break; }
                catch (IOException) { if (k > 100) throw; System.Threading.Thread.Sleep(2); }
            }
            acts.Clear();
        }

        /// <summary>Pixels of the pen for a step of the mouse (GestureCaster.drawSensitivity x the axis).</summary>
        const float PenPixels = 1.4f;
        /// <summary>Degrees of the camera for a step of the mouse.</summary>
        const float LookDegrees = 0.24f;

        /// <summary>Lines from corner to corner, <paramref name="pixels"/> a unit; y is up.</summary>
        static void Lines(IList<Vector2> corners, int from, int to, float pixels)
        {
            for (int i = from; i < to; i++)
            {
                Vector2 d = (corners[i + 1] - corners[i]) * pixels / PenPixels;
                Act("move", d.x, -d.y, 9);
            }
        }

        const float Unit = 110f;

        static void DrawWhole(string rune)
        {
            Vector2[] c = GestureTemplates.Corners(rune);
            Act("down", 0); Act("wait", 50);
            Lines(c, 0, c.Length - 1, Unit);
            Act("wait", 50); Act("up", 0);
        }

        /// <summary>The first lines of a rune, the button still down.</summary>
        static void DrawPart(string rune, int lines)
        {
            Act("down", 0); Act("wait", 50);
            Lines(GestureTemplates.Corners(rune), 0, lines, Unit);
            Act("wait", 60);
        }

        static void ThrowAway() { Act("click", 2); Act("up", 0); }

        // ---------------------------------------------------------------- places

        /// <summary>Open floor: somebody to look at 9 m ahead, and nothing over it.</summary>
        static bool FindPlace()
        {
            for (int ring = 0; ring < 14; ring++)
                for (int a = 0; a < 16; a++)
                {
                    Vector3 p = Quaternion.Euler(0f, a * 22.5f, 0f) * Vector3.forward * (ring * 2f);
                    for (int d = 0; d < 8; d++)
                    {
                        Vector3 way = Quaternion.Euler(0f, d * 45f, 0f) * Vector3.forward;
                        float floor;
                        if (!Floor(p, out floor)) break;
                        bool open = true;
                        for (float z = -4f; z <= 10f && open; z += 1f)
                            for (float x = -2f; x <= 2f && open; x += 2f)
                            {
                                float here;
                                open = Floor(p + way * z + Vector3.Cross(Vector3.up, way) * x, out here) && Mathf.Abs(here - floor) < 0.05f;
                            }
                        if (!open) continue;
                        place = new Vector3(p.x, floor + 0.05f, p.z);
                        ahead = way;
                        yaw = d * 45f;
                        return true;
                    }
                }
            return false;
        }

        /// <summary>The floor under a spot with nothing over it for 9 m.</summary>
        static bool Floor(Vector3 p, out float y)
        {
            RaycastHit h;
            y = 0f;
            if (!Physics.SphereCast(new Vector3(p.x, 9f, p.z), 0.3f, Vector3.down, out h, 12f, ~0, QueryTriggerInteraction.Ignore)) return false;
            y = h.point.y;
            return h.normal.y > 0.99f && y < 1f;
        }

        static ulong Ping { get { return NetworkManager.Singleton.NetworkConfig.NetworkTransport.GetCurrentRtt(guest.OwnerClientId); } }
        static GestureCaster Hands(PlayerNet p) { return p.GetComponent<GestureCaster>(); }
        static float Hp(PlayerNet p) { return p.GetComponent<Health>().Current; }

        /// <summary>Both on their feet, unhurt, empty-handed, <paramref name="apart"/> metres from each other.</summary>
        static IEnumerator Set(float apart)
        {
            foreach (Projectile p in Projectile.Live.ToArray()) if (p != null) UnityEngine.Object.Destroy(p.gameObject);
            GestureCaster h = Hands(foe);
            if (h.BotDrawing) h.BotFinishDraw(null, CastQuality.Fizzle);
            h.BotDrop();
            PlayerMotor body = foe.GetComponent<PlayerMotor>();
            body.TeleportTo(place + ahead * apart, yaw + 180f);
            body.ScriptedYaw = yaw + 180f;
            body.ScriptedMove = Vector2.zero;           // or it walks on the way its brain was going when it was switched off
            foe.GetComponent<Health>().ResetToFull();
            Act("up", 0);
            if (guest.Held.Value != 0 || guest.Drawing.Value) Act("click", 2);
            Give();
            var spot = new GameObject("Spot");
            spot.transform.SetPositionAndRotation(place, Quaternion.Euler(0f, yaw, 0f));
            guest.ServerRespawnAt(spot.transform);
            UnityEngine.Object.Destroy(spot);
            yield return Until(() => (guest.transform.position - place).magnitude < 0.5f && guest.Held.Value == 0 && !guest.Drawing.Value && HangingRune.All.Count == 0, 6f);
            if (!came) log.AppendLine("  (not set: guest at " + (guest.transform.position - place) + ", holds " + guest.Held.Value + ", draws " + guest.Drawing.Value + ", runes " + HangingRune.All.Count + ")");
            yield return Seconds(0.3f);
        }

        /// <summary>Everything ready again: the longest cooldown and lock there are.</summary>
        static IEnumerator Rest() { yield return Seconds(5f); }

        /// <summary>Yaw and pitch somebody at <paramref name="feet"/> looks along with <paramref name="at"/> under the crosshair.</summary>
        static Vector2 LookTo(Vector3 feet, Vector3 at)
        {
            Vector2 look = Vector2.zero;
            for (int i = 0; i < 8; i++)
            {
                Vector3 pivot = feet + Vector3.up * 1.55f + Quaternion.Euler(look.y, look.x, 0f) * Vector3.right * 0.5f;
                Vector3 e = Quaternion.LookRotation(at - pivot).eulerAngles;
                look = new Vector2(e.y, Mathf.DeltaAngle(0f, e.x));
            }
            return look;
        }

        /// <summary>Turns the guest until it aims at a point, by what its own machine says it aims at.</summary>
        static IEnumerator Aim(Func<Vector3> at)
        {
            for (int k = 0; k < 6; k++)
            {
                yield return Seconds(0.8f);       // there and back, and the aim it tells of swings after the camera
                Vector2 now = LookTo(guest.transform.position, guest.AimPoint.Value), want = LookTo(guest.transform.position, at());
                float dx = Mathf.DeltaAngle(now.x, want.x), dy = Mathf.DeltaAngle(now.y, want.y);
                if (Mathf.Abs(dx) < 0.6f && Mathf.Abs(dy) < 0.6f) yield break;
                Act("move", dx / LookDegrees, dy / LookDegrees, 12);
                Give();
            }
        }

        static Vector3 Chest(PlayerNet p) { return p.GetComponent<Hurtbox>().Centre; }

        static readonly CastQuality[] Quality = { CastQuality.Fizzle, CastQuality.Weak, CastQuality.Clean, CastQuality.Perfect };

        /// <summary>The foe throws, as a bot does, but with no cooldown and no rune: from its hand at the guest.</summary>
        static void FoeThrows(byte spell, int tier, float aside = 0f)
        {
            Vector3 from = foe.transform.position + Vector3.up * 1.35f - ahead * 0.6f + Vector3.Cross(Vector3.up, ahead) * aside;
            foe.RequestCast(new CastData
            {
                Spell = spell, Quality = (byte)Quality[tier], Muzzle = from, Direction = (Chest(guest) - from).normalized,
                Feet = foe.transform.position, SentAt = NetworkManager.Singleton.ServerTime.Time
            });
        }

        static void FoeHolds(byte spell, int tier)
        {
            GestureCaster h = Hands(foe);
            typeof(GestureCaster).GetMethod("ClearHeld", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(h, null);
            h.BotBeginDraw();
            h.BotFinishDraw(h.SpellByIndex(spell), Quality[tier]);
        }

        static IEnumerator FoeDraws(string rune, int lines)
        {
            GestureCaster h = Hands(foe);
            if (!h.BotDrawing) h.BotBeginDraw();
            Vector2[] c = GestureTemplates.Corners(rune);
            for (int i = 0; i < lines; i++)
                for (int k = 0; k <= 8; k++)
                {
                    h.BotStrokePoint(Vector2.Lerp(c[i], c[i + 1], k / 8f) * 0.13f);
                    yield return null;
                }
        }

        static HangingRune RuneOf(PlayerNet p)
        {
            foreach (HangingRune r in HangingRune.All) if (r != null && r.Hangs && r.Author == p.AttackerId) return r;
            return null;
        }

        static string InHand(PlayerNet p) { return p.Held.Value == 0 ? "nothing" : Hands(p).SpellByIndex((byte)(p.Held.Value - 1)).displayName; }

        // ---------------------------------------------------------------- the tricks

        static IEnumerator All()
        {
            BotBrain brain = foe.GetComponent<BotBrain>();
            brain.enabled = false;
            if (!FindPlace()) { Check("a place to do it", "open floor", "none", false); yield break; }
            if (PlayerNet.Local != null) PlayerNet.Local.GetComponent<PlayerMotor>().TeleportTo(place - ahead * 3.5f + Vector3.Cross(Vector3.up, ahead) * 1.5f, yaw);
            yield return Until(() => Ping < 150, 20f);         // it is long after a map has loaded
            log.AppendLine("guest " + guest.DisplayName + " at " + place + " looking " + yaw + ", ping " + Ping + " ms");

            log.AppendLine("== hanging runes");
            yield return Hanging();
            log.AppendLine("== the same element in the hand");
            yield return Same();
            log.AppendLine("== a baited interrupt");
            yield return Bait();

            Act("up", 0); Act("click", 2);
            Give();
            yield return Seconds(1f);
            brain.enabled = true;
        }

        static IEnumerator Hanging()
        {
            // the guest throws one away
            yield return Set(5f);
            DrawPart(GestureTemplates.Ehwaz, 2); ThrowAway(); Give();
            yield return Until(() => RuneOf(guest) != null, 4f);
            HangingRune r = RuneOf(guest);
            Check("guest throws half an air away", "2 lines over its head", r == null ? "nothing hangs" : r.Corners.Length - 1 + " lines, " + N(r.transform.position.y - guest.transform.position.y) + " m up, " + N(r.TimeLeft) + " s left",
                  r != null && r.Corners.Length == 3 && Mathf.Abs(r.transform.position.y - guest.transform.position.y - SpellTiers.HangHeight) < 0.3f);

            // the foe finishes it
            if (r != null)
            {
                Vector2[] was = r.Corners;
                Hands(foe).BotBeginDraw(r);
                bool drew = Hands(foe).BotDrawing;
                Vector2 last = Vector2.zero, right = new Vector2(1f, 1f).normalized;
                for (int k = 1; k <= 6; k++) { Hands(foe).BotStrokePoint(last + right * (0.1f * k / 6f)); yield return null; }
                last += right * 0.1f;
                for (int k = 1; k <= 6; k++) { Hands(foe).BotStrokePoint(last + Vector2.down * (0.1f * k / 6f)); yield return null; }
                Hands(foe).BotFinishDraw(Hands(foe).SpellByIndex(Air), CastQuality.Clean);
                Check("the foe finishes the guest's rune", "air in its hand, nothing hanging", InHand(foe) + ", " + (RuneOf(guest) == null ? "nothing hangs" : "still hangs"),
                      drew && foe.Held.Value == Air + 1 && RuneOf(guest) == null);
            }

            // the guest finishes the foe's, of an element it has just used itself
            yield return Set(5f);
            DrawWhole(GestureTemplates.Kenaz); Give();
            yield return Until(() => guest.Held.Value == Fire + 1, 4f);
            Check("guest draws a fire", "fire in its hand", InHand(guest), came);
            yield return Aim(() => foe.transform.position + Vector3.up * 3.4f);
            Act("click", 0); Give();
            yield return Until(() => guest.Held.Value == 0, 3f);
            yield return Seconds(1f);                   // that fire goes by, or it breaks the rune
            yield return FoeDraws(GestureTemplates.Kenaz, 1);
            Hands(foe).BotCancelDraw();
            bool hangs = RuneOf(foe) != null;
            yield return Seconds(0.4f);
            int taken = HangingRune.TakenUp;
            Continue(GestureTemplates.Kenaz, 1); Give();
            yield return Until(() => guest.Held.Value != 0, 3f);
            Check("guest finishes the foe's half fire, its own still cooling down", "fire in its hand, nothing hanging", InHand(guest) + ", " + (HangingRune.TakenUp > taken ? "taken up, " : "never taken up, ") + (RuneOf(foe) == null ? "nothing hangs" : "still hangs"),
                  hangs && HangingRune.TakenUp > taken && guest.Held.Value == Fire + 1 && RuneOf(foe) == null);

            // taken and let go of untouched
            yield return Set(5f);
            yield return Aim(() => foe.transform.position + Vector3.up * 3.4f);
            yield return FoeDraws(GestureTemplates.Ehwaz, 2);
            Hands(foe).BotCancelDraw();
            r = RuneOf(foe);
            Vector3 hung = r != null ? r.transform.position : Vector3.zero;
            float until = r != null ? Time.time + r.TimeLeft : 0f;
            yield return Seconds(0.4f);
            taken = HangingRune.TakenUp;
            Act("down", 0); Act("wait", 250); Act("up", 0); Give();
            yield return Until(() => RuneOf(foe) == null, 1.5f);
            bool tookIt = came && HangingRune.TakenUp > taken;
            yield return Until(() => RuneOf(foe) != null, 1.5f);
            r = RuneOf(foe);
            Check("guest takes one up and lets go", "gone, then back where it was, with the time it had left",
                  (tookIt ? "gone, " : "never gone, ") + (r == null ? "not back" : "back " + N((r.transform.position - hung).magnitude) + " m off, time " + N(Time.time + r.TimeLeft - until) + " s off"),
                  tookIt && r != null && (r.transform.position - hung).magnitude < 0.05f && Mathf.Abs(Time.time + r.TimeLeft - until) < 0.1f);

            // somebody was first: the host has it no more, the guest does not know yet
            yield return Set(5f);
            yield return Aim(() => foe.transform.position + Vector3.up * 3.4f);
            yield return FoeDraws(GestureTemplates.Ehwaz, 2);
            Hands(foe).BotCancelDraw();
            yield return Seconds(0.4f);
            r = RuneOf(foe);
            hangs = r != null;
            if (hangs) r.Taken();
            Act("down", 0); Act("wait", 900); Act("up", 0); Give();
            yield return Until(() => guest.Drawing.Value, 1.5f);
            bool began = came;
            yield return Until(() => !guest.Drawing.Value, 0.7f);
            bool ended = came;
            yield return Seconds(0.9f);
            DrawWhole(GestureTemplates.Laguz); Give();
            yield return Until(() => guest.Held.Value != 0, 3f);
            Check("guest reaches for one somebody else has just got", "its hand emptied, and the next rune drawn as usual",
                  (hangs ? "" : "nothing hung, ") + (began ? "began, " : "never began, ") + (ended ? "stopped" : "went on") + ", then drew " + InHand(guest), hangs && began && ended && guest.Held.Value == Ice + 1);

            // broken by a shot, both ways
            yield return Set(5f);
            DrawWhole(GestureTemplates.Sowulo); Give();
            yield return Until(() => guest.Held.Value != 0, 4f);
            yield return Aim(() => foe.transform.position + Vector3.up * 3.4f);
            yield return FoeDraws(GestureTemplates.Ehwaz, 2);
            Hands(foe).BotCancelDraw();
            yield return Seconds(0.3f);
            int broken = HangingRune.Broken;
            Act("click", 0); Give();
            yield return Until(() => RuneOf(foe) == null, 1.5f);
            Check("guest shoots the foe's rune", "broken", HangingRune.Broken > broken ? "broken" : "hangs on, the guest holds " + InHand(guest), HangingRune.Broken == broken + 1);

            yield return Set(5f);
            DrawPart(GestureTemplates.Ehwaz, 2); ThrowAway(); Give();
            yield return Until(() => RuneOf(guest) != null, 4f);
            r = RuneOf(guest);
            broken = HangingRune.Broken;
            if (r != null)
            {
                Vector3 from = foe.transform.position + Vector3.up * 1.35f - ahead * 0.6f;
                foe.RequestCast(new CastData { Spell = Lightning, Quality = (byte)CastQuality.Clean, Muzzle = from, Direction = (r.transform.position - from).normalized,
                                               Feet = foe.transform.position, SentAt = NetworkManager.Singleton.ServerTime.Time });
                yield return Until(() => HangingRune.Broken > broken, 1.5f);
                // and the guest saw it go: reaching for it now only begins a rune of its own, from nothing
            }
            Check("the foe shoots the guest's rune", "broken", HangingRune.Broken > broken ? "broken" : "hangs on", HangingRune.Broken == broken + 1);
        }

        /// <summary>The guest takes up what it looks at and draws the rest of the rune, <paramref name="hung"/> lines being there.</summary>
        static void Continue(string rune, int hung)
        {
            Vector2[] c = GestureTemplates.Corners(rune);
            float longest = 0f;
            for (int i = 0; i < hung; i++) longest = Mathf.Max(longest, (c[i + 1] - c[i]).magnitude);
            Act("down", 0); Act("wait", 80);
            Lines(c, hung, c.Length - 1, 90f / longest);
            Act("wait", 50); Act("up", 0);
        }

        static IEnumerator Same()
        {
            yield return Rest();
            yield return Set(8f);
            DrawWhole(GestureTemplates.Kenaz); Give();
            yield return Until(() => guest.Held.Value == Fire + 1, 4f);
            float hp = Hp(guest);
            FoeThrows(Fire, 3);
            yield return Until(() => guest.Held.Value == 0, 2.5f);
            bool emptied = came;
            yield return Seconds(1f);
            Check("fire III at a guest holding fire", "no damage, the hand empty", N(hp - Hp(guest)) + " damage, holds " + InHand(guest) + (guest.GetComponent<Burning>() != null ? ", burning" : ""),
                  emptied && hp - Hp(guest) < 0.01f && guest.GetComponent<Burning>() == null);
            DrawWhole(GestureTemplates.Kenaz); Give();
            yield return Until(() => guest.Held.Value != 0, 3f);
            Check("and a new fire at once", "fire in its hand: it cost no cooldown", InHand(guest), guest.Held.Value == Fire + 1);

            hp = Hp(guest);
            FoeThrows(Fire, 1, 1.2f);           // as from two people: out of one hand they would run into each other
            yield return Seconds(0.05f);
            FoeThrows(Fire, 1, -1.2f);
            yield return Seconds(2f);
            Check("two fires one after the other", "one swallowed, one hits", N(hp - Hp(guest)) + " damage, holds " + InHand(guest), hp - Hp(guest) > 1f && hp - Hp(guest) < 25f && guest.Held.Value == 0);

            yield return Set(8f);
            DrawWhole(GestureTemplates.Laguz); Give();
            yield return Until(() => guest.Held.Value == Ice + 1, 4f);
            hp = Hp(guest);
            FoeThrows(Fire, 1);
            yield return Seconds(1.5f);
            Check("fire at a guest holding ice", "it hurts", N(hp - Hp(guest)) + " damage", hp - Hp(guest) > 1f);

            yield return Rest();
            yield return Set(8f);
            DrawWhole(GestureTemplates.Kenaz); Give();
            yield return Until(() => guest.Held.Value == Fire + 1, 4f);
            yield return Aim(() => Chest(foe));
            FoeHolds(Fire, 1);
            hp = Hp(foe);
            Act("click", 0); Give();
            yield return Until(() => foe.Held.Value == 0, 2.5f);
            yield return Seconds(0.6f);
            Check("guest's fire at a foe holding fire", "no damage, the hand empty", N(hp - Hp(foe)) + " damage, holds " + InHand(foe), hp - Hp(foe) < 0.01f && foe.Held.Value == 0 && guest.Held.Value == 0);
        }

        static IEnumerator Bait()
        {
            // the guest baits: thrown away as the shot comes
            yield return Rest();
            yield return Set(8f);
            DrawPart(GestureTemplates.Kenaz, 1); ThrowAway(); Give();
            yield return Until(() => guest.Drawing.Value, 3f);
            yield return Until(() => !guest.Drawing.Value, 3f);
            FoeThrows(Air, 1);
            yield return Until(() => guest.Steady.Value, 2f);
            Check("air at a guest that has just thrown its rune away", "steady hands", came ? "steady" : "not steady", came);
            Act("down", 0); Act("wait", 50);
            Lines(GestureTemplates.Corners(GestureTemplates.Laguz), 0, 1, Unit);
            Act("wait", 1300);
            Lines(GestureTemplates.Corners(GestureTemplates.Laguz), 1, 2, Unit);
            Act("wait", 50); Act("up", 0);
            Give();
            yield return Until(() => guest.Drawing.Value, 2f);
            yield return Seconds(0.2f);
            FoeThrows(Air, 2);
            yield return Until(() => guest.Held.Value != 0, 4f);
            Check("air at its next rune", "the rune holds, ice in the hand", InHand(guest), guest.Held.Value == Ice + 1);
            yield return Seconds(0.5f);
            Check("after that rune", "steady no more", guest.Steady.Value ? "still steady" : "not steady", !guest.Steady.Value);

            // no bait: the shot comes while it draws
            yield return Rest();
            yield return Set(8f);
            DrawPart(GestureTemplates.Kenaz, 2); Act("wait", 2500); Act("up", 0); Give();
            yield return Until(() => guest.Drawing.Value, 3f);
            yield return Seconds(0.9f);
            FoeThrows(Air, 1);
            yield return Until(() => !guest.Drawing.Value, 2f);
            bool stopped = came;
            yield return Until(() => RuneOf(guest) != null, 1f);
            HangingRune r = RuneOf(guest);
            Check("air at a guest drawing a fire", "knocked out, a line of it hangs, not steady",
                  (stopped ? "knocked out, " : "draws on, ") + (r == null ? "nothing hangs" : r.Corners.Length - 1 + " line hangs") + (guest.Steady.Value ? ", steady" : ", not steady"),
                  stopped && r != null && r.Corners.Length == 2 && !guest.Steady.Value);
            yield return Seconds(1.2f);
            Act("up", 0); DrawWhole(GestureTemplates.Kenaz); Give();
            yield return Seconds(1.6f);
            Check("and a fire again at once", "locked: nothing made", InHand(guest), guest.Held.Value == 0);

            // too late
            yield return Rest();
            yield return Set(8f);
            DrawPart(GestureTemplates.Kenaz, 1); ThrowAway(); Give();
            yield return Until(() => guest.Drawing.Value, 3f);
            yield return Until(() => !guest.Drawing.Value, 3f);
            yield return Seconds(SpellTiers.BaitWindow + 0.3f);
            FoeThrows(Air, 1);
            yield return Until(() => guest.Steady.Value, 1.5f);
            Check("air over a second after it was thrown away", "not steady", came ? "steady" : "not steady", !came);

            // the foe baits the guest's air
            yield return Rest();
            yield return Set(8f);
            DrawWhole(GestureTemplates.Ehwaz); Give();
            yield return Until(() => guest.Held.Value == Air + 1, 4f);
            bool had = came;
            yield return Aim(() => Chest(foe));
            yield return FoeDraws(GestureTemplates.Kenaz, 1);
            Act("click", 0); Give();
            yield return Until(() => guest.Held.Value == 0, 2f);
            Hands(foe).BotCancelDraw();
            yield return Until(() => foe.Steady.Value, 1.5f);
            Check("the foe baits the guest's air", "steady hands", had ? (came ? "steady" : "not steady") : "the guest made no air", had && came);
        }
    }
}
