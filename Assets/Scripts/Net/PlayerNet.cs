using System.Collections;
using System.Collections.Generic;
using MageCast.Combat;
using MageCast.Gestures;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace MageCast
{
    /// <summary>
    /// The network side of one player. Who decides what:
    ///
    ///   movement, aim, drawing       the player themselves -- anything else is lag on every input
    ///   whether a spell hit, damage  the server, once -- so a hit counts exactly once
    ///   being pushed, slowed, thrown the player's own machine, told by the server -- it owns the body
    ///
    /// Everybody else's copy of a player is a puppet: its motor and caster are switched off, it is
    /// moved by the network, and this class plays out what the real one did -- the glyph forming over
    /// its head, the spell leaving its hands.
    /// </summary>
    public class PlayerNet : NetworkBehaviour
    {
        /// <summary>This machine's own player, once spawned.</summary>
        public static PlayerNet Local { get; private set; }

        /// <summary>Every player currently in the game, on this machine.</summary>
        public static readonly List<PlayerNet> All = new List<PlayerNet>();

        public readonly NetworkVariable<bool> Drawing = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public readonly NetworkVariable<bool> Grounded = new NetworkVariable<bool>(true,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        /// <summary>A spell in hand -- the puppet walks instead of jogging, like its owner.</summary>
        public readonly NetworkVariable<bool> Holding = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        /// <summary>Which spell is in the hand: its index + 1, 0 for an empty one. See <see cref="HeldElement"/>.</summary>
        public readonly NetworkVariable<byte> Held = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        /// <summary>
        /// The spell in this player's hand as far as this machine knows, GestureCaster.NoSpell for none: what
        /// a shot of the same element is swallowed by (GestureCaster.Soaks). On the server a spell that has just
        /// swallowed one counts as gone at once, not only when its owner has heard of it -- two fires close
        /// together are not both stopped by one.
        /// </summary>
        public byte HeldElement { get { return Held.Value == 0 || soakSpent ? GestureCaster.NoSpell : (byte)(Held.Value - 1); } }

        /// <summary>When what is in the hand last changed, as seen here.</summary>
        public float HeldSince { get; private set; }

        bool soakSpent;

        /// <summary>The next rune cannot be knocked out of the hand (GestureCaster.Steady): sparks round the hands, for everyone.</summary>
        public readonly NetworkVariable<bool> Steady = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        /// <summary>Pulling up onto a ledge, for everyone else's animator: the edge (w = the floor below)
        /// and the direction into the wall. Written before Climbing, so they are there when it turns on.</summary>
        public readonly NetworkVariable<Vector4> ClimbEdge = new NetworkVariable<Vector4>(Vector4.zero,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<Vector3> ClimbInto = new NetworkVariable<Vector3>(Vector3.forward,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<bool> Climbing = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        /// <summary>What the player is looking at, so a puppet's head turns the same way.</summary>
        public readonly NetworkVariable<Vector3> AimPoint = new NetworkVariable<Vector3>(Vector3.zero,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public readonly NetworkVariable<FixedString32Bytes> PlayerName = new NetworkVariable<FixedString32Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public readonly NetworkVariable<int> Kills = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> Deaths = new NetworkVariable<int>(0);

        /// <summary>Played by the server rather than a person (MatchDirector.SpawnBot, BotBrain).</summary>
        public readonly NetworkVariable<bool> Bot = new NetworkVariable<bool>(false);
        public readonly NetworkVariable<int> BotNumber = new NetworkVariable<int>(0);
        public bool IsBot { get { return Bot.Value; } }

        /// <summary>The side in a team game, 1 or 2; 0 in a free-for-all and in training. See Teams.</summary>
        public readonly NetworkVariable<int> Team = new NetworkVariable<int>(0);

        public const ulong BotIdBase = 1000;

        /// <summary>
        /// Who this player is when it hurts somebody or lays a patch: the client for a person, a number
        /// of its own for a bot. Every bot lives on the server's client id, and credited by that, every
        /// kill a bot made would have gone to the host.
        /// </summary>
        public ulong AttackerId { get { return IsBot ? BotIdBase + (ulong)BotNumber.Value : OwnerClientId; } }

        /// <summary>Server: the number of the bot about to be spawned, read once as it spawns.</summary>
        public static int SpawningBot;

        [SerializeField] float respawnSeconds = 3f;

        /// <summary>How often the forming glyph is sent, in seconds. 20 a second reads as live.</summary>
        const float StrokeSendInterval = 0.05f;

        GestureCaster caster;
        PlayerMotor motor;
        Health health;
        CharacterController body;
        OwnerNetworkTransform netTransform;
        GlyphDisplay glyph;

        readonly List<Vector2> pendingPoints = new List<Vector2>();
        float nextStrokeSend;

        /// <summary>Set when this copy is somebody else's player, played back from the network.</summary>
        public bool IsRemote { get { return IsSpawned && !IsOwner; } }

        /// <summary>Somebody else's body as it is shown here, which is a little behind Grounded and Climbing.</summary>
        public bool ShownInAir { get { return netTransform != null && netTransform.ShownInAir; } }
        public bool ShownClimbing { get { return netTransform != null && netTransform.ShownClimbing; } }
        public bool ShownLoose { get { return netTransform != null && netTransform.ShownLoose; } }

        /// <summary>Goes up whenever the body is put somewhere at once: there is no going on from where it was.</summary>
        public int TimesPut { get { return netTransform != null ? netTransform.Jumps : 0; } }

        public string DisplayName
        {
            get
            {
                string n = PlayerName.Value.ToString();
                return string.IsNullOrEmpty(n) ? "Player " + (OwnerClientId + 1) : n;
            }
        }

        /// <summary>When this machine last saw the player go down -- for the respawn countdown.</summary>
        public float DiedAt { get; private set; }
        public float RespawnSeconds { get { return respawnSeconds; } }

        void Awake()
        {
            caster = GetComponent<GestureCaster>();
            motor = GetComponent<PlayerMotor>();
            health = GetComponent<Health>();
            body = GetComponent<CharacterController>();
            netTransform = GetComponent<OwnerNetworkTransform>();
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);

            if (IsServer && SpawningBot > 0)
            {
                Bot.Value = true;
                BotNumber.Value = SpawningBot;
                PlayerName.Value = new FixedString32Bytes("Bot " + SpawningBot);
                SpawningBot = 0;
            }

            if (IsOwner && IsBot)
            {
                // A bot, run on this machine (the server): its body moves here, but no keyboard, mouse,
                // camera or HUD of this machine belongs to it. Shown like anybody else's player.
                if (motor != null) { motor.MakeBot(); motor.TeleportTo(transform.position, transform.eulerAngles.y); }
                if (caster != null) caster.MakeBot();
                SetEnabled<SpellBar>(false);
                SetEnabled<AimSurfaceMarker>(false);
                SetEnabled<PlayerHud>(false);
                if (GetComponent<HealthBar>() == null) gameObject.AddComponent<HealthBar>();
                glyph = gameObject.AddComponent<GlyphDisplay>();
            }
            else if (IsOwner)
            {
                Local = this;
                PlayerName.Value = new FixedString32Bytes(NetSession.SafeName(NetSession.PlayerName));

                // Netcode creates the body and only then puts it at the spawn point. A CharacterController
                // keeps its own idea of where it is, and its first Move put the guest back at the origin --
                // inside the central massif, from where it fell out of the world. Measured on the first
                // online test: the host spawned the guest at SpawnB_1, the guest's copy stood at y -13.8.
                if (motor != null) motor.TeleportTo(transform.position, transform.eulerAngles.y);

                ThirdPersonCamera cam = FindObjectOfType<ThirdPersonCamera>();
                if (cam != null) cam.SetTarget(transform, transform.eulerAngles.y);
            }
            else
            {
                // A puppet. Its own input must never run -- two copies of GestureCaster reading one
                // mouse would draw the same glyph twice, and a second motor would fight the network
                // for the position.
                SetEnabled<PlayerMotor>(false);
                SetEnabled<GestureCaster>(false);
                SetEnabled<SpellBar>(false);
                SetEnabled<AimSurfaceMarker>(false);
                SetEnabled<PlayerHud>(false);

                // somebody else's health is read off the bar over their head, your own off the HUD
                if (GetComponent<HealthBar>() == null) gameObject.AddComponent<HealthBar>();
                glyph = gameObject.AddComponent<GlyphDisplay>();
            }

            health.Changed += OnHealthChanged;
            health.Died += OnDied;
            Held.OnValueChanged += OnHeldChanged;
            Steady.OnValueChanged += OnSteadyChanged;
            if (Steady.Value) SteadyHands.Show(gameObject, true);
            ApplyAlive(!health.IsDead);
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            health.Changed -= OnHealthChanged;
            health.Died -= OnDied;
            Held.OnValueChanged -= OnHeldChanged;
            Steady.OnValueChanged -= OnSteadyChanged;

            if (Local == this)
            {
                Local = null;
                GameInput.LocalDead = false;
                ThirdPersonCamera cam = FindObjectOfType<ThirdPersonCamera>();
                if (cam != null) cam.SetTarget(null, 0f);
            }
        }

        void SetEnabled<T>(bool on) where T : Behaviour
        {
            T c = GetComponent<T>();
            if (c != null) c.enabled = on;
        }

        void Update()
        {
            // Out of the world, however it came about: down, credited to nobody, and back at a spawn like after
            // any other death -- there was no way back from a fall like that at all.
            if (IsSpawned && IsServer && !health.IsDead && transform.position.y < World.MapEdge.Bottom)
                health.TakeDamage(health.Max * 10f);

            if (!IsSpawned || !IsOwner) return;

            // NetworkVariables only send when the value actually changes, so writing every frame is free
            if (motor != null) Grounded.Value = motor.IsGrounded;
            if (motor != null && motor.IsClimbing)
            {
                Vector3 e = motor.ClimbEdge;
                ClimbEdge.Value = new Vector4(e.x, e.y, e.z, motor.ClimbFloor);
                ClimbInto.Value = motor.ClimbInto;
            }
            if (motor != null) Climbing.Value = motor.IsClimbing;
            if (caster != null) { Holding.Value = caster.HeldSpell != null; Held.Value = InHand(); Steady.Value = caster.Steady; }

            if (pendingPoints.Count > 0 && Time.time >= nextStrokeSend) FlushStroke();
        }

        void OnHeldChanged(byte was, byte now)
        {
            HeldSince = Time.time;
            soakSpent = false;
        }

        void OnSteadyChanged(bool was, bool now) { SteadyHands.Show(gameObject, now); }

        /// <summary>What only the owner's machine can tell, said over their head on every screen.</summary>
        public enum Said : byte { Baited, Unbroken }

        public void OwnerSays(Said what)
        {
            if (!IsSpawned) return;
            Steady.Value = caster.Steady;
            if (IsServer) SaysClientRpc(what); else SaysServerRpc(what);
        }

        [ServerRpc]
        void SaysServerRpc(Said what) { SaysClientRpc(what); }

        [ClientRpc]
        void SaysClientRpc(Said what)
        {
            if (what == Said.Baited) caster.ShowBaited();
            else WorldPopups.Word(transform, "UNBROKEN", SteadyHands.Gold, true);
        }

        /// <summary>Owner: what <see cref="Held"/> should say.</summary>
        byte InHand() { return caster.HeldSpell != null ? (byte)(caster.IndexOf(caster.HeldSpell) + 1) : (byte)0; }

        // ---------------------------------------------------------------- the forming glyph

        /// <summary>Owner: a draw has started.</summary>
        public void OwnerStrokeBegin()
        {
            if (!IsSpawned) return;
            Drawing.Value = true;
            pendingPoints.Clear();
            if (IsServer) StrokeBeginClientRpc(); else StrokeBeginServerRpc();
        }

        /// <summary>
        /// Owner: one more point of the stroke, in units of screen height from the screen centre -- the
        /// drawing cursor starts in the centre, so the glyph comes out the same whatever the resolution.
        /// </summary>
        public void OwnerStrokePoint(Vector2 point)
        {
            if (!IsSpawned) return;
            pendingPoints.Add(point);
        }

        /// <summary>Owner: the draw is over, one way or another.</summary>
        public void OwnerStrokeEnd(StrokeOutcome outcome, byte spell, byte tier = 0)
        {
            if (!IsSpawned) return;
            if (pendingPoints.Count > 0) FlushStroke();
            Drawing.Value = false;
            Held.Value = InHand();
            if (IsServer) StrokeEndClientRpc(outcome, spell, tier); else StrokeEndServerRpc(outcome, spell, tier);
        }

        void FlushStroke()
        {
            Vector2[] batch = pendingPoints.ToArray();
            pendingPoints.Clear();
            nextStrokeSend = Time.time + StrokeSendInterval;
            if (IsServer) StrokePointsClientRpc(batch); else StrokePointsServerRpc(batch);
        }

        [ServerRpc]
        void StrokeBeginServerRpc() { StrokeBeginClientRpc(); }

        [ServerRpc]
        void StrokePointsServerRpc(Vector2[] points) { StrokePointsClientRpc(points); }

        [ServerRpc]
        void StrokeEndServerRpc(StrokeOutcome outcome, byte spell, byte tier) { StrokeEndClientRpc(outcome, spell, tier); }

        [ClientRpc]
        void StrokeBeginClientRpc()
        {
            if ((IsOwner && !IsBot) || glyph == null) return;
            glyph.Begin(Steady.Value);
        }

        [ClientRpc]
        void StrokePointsClientRpc(Vector2[] points)
        {
            if ((IsOwner && !IsBot) || glyph == null) return;
            glyph.Add(points);
        }

        [ClientRpc]
        void StrokeEndClientRpc(StrokeOutcome outcome, byte spell, byte tier)
        {
            if (IsOwner && !IsBot) return;
            if (glyph != null) glyph.End(outcome, caster.SpellColour(spell));

            // the outcomes that produce no spell still deserve a word -- a fizzle is the moment to push
            switch (outcome)
            {
                // tier 1/2 on a fizzle: drawn fine, but the element was not ready / locked (GestureCaster.NotReady)
                case StrokeOutcome.Fizzle:
                    WorldPopups.Word(transform, tier == 2 ? "LOCKED" : tier == 1 ? "NOT READY" : "FIZZLE", GestureCaster.FailColour);
                    break;
                // tier 1 here means the interrupt locked that element (see GestureCaster.Interrupt)
                case StrokeOutcome.Interrupted:
                    WorldPopups.Word(transform, tier > 0 ? "INTERRUPTED - " + caster.SpellByIndex(spell).displayName + " LOCKED"
                                                          : "INTERRUPTED", GestureCaster.FailColour);
                    break;
                case StrokeOutcome.Lost: WorldPopups.Word(transform, "DROPPED", GestureCaster.FailColour); break;
                // the spell exists from here on -- its name and tier go up now, not when it is sent (and
                // again if a tier III falls to II in the hand)
                case StrokeOutcome.Held: caster.AnnounceCreated(spell, tier); break;
                case StrokeOutcome.Sent: if (spell == GestureCaster.MisfireId) caster.AnnounceCreated(spell, 1); break;
            }
        }

        // ---------------------------------------------------------------- the same element in the hand

        /// <summary>
        /// Server: the spell in this player's hand has just swallowed a shot of its own element. Everyone sees
        /// it; the owner's machine, if it is another one, lets go of the spell.
        /// </summary>
        public void ServerSoaked(byte element)
        {
            if (!IsServer) return;
            if (!IsOwner) soakSpent = true;
            SoakedClientRpc(element);
        }

        [ClientRpc]
        void SoakedClientRpc(byte element)
        {
            if (IsOwner && !IsServer) caster.LoseToSoak(element);
            if (glyph != null) glyph.End(StrokeOutcome.Soaked, caster.SpellColour(element));
            caster.ShowSoaked(element);
        }

        // ---------------------------------------------------------------- runes left hanging in the air
        //
        // The server has the runes: it numbers them, says who got one and which was broken. Everybody has a copy
        // to look at. Sent through whoever left it or reached for it.

        /// <summary>Owner: a rune let go of half drawn stays hanging at <paramref name="at"/>.</summary>
        public void OwnerHang(Vector2[] corners, Vector3 at)
        {
            if (!IsSpawned) return;
            if (IsServer) ServerHang(corners, at, SpellTiers.HangSeconds, AttackerId); else HangServerRpc(corners, at);
        }

        [ServerRpc]
        void HangServerRpc(Vector2[] corners, Vector3 at)
        {
            if (corners == null || corners.Length < 2 || corners.Length > 8) return;
            ServerHang(corners, at, SpellTiers.HangSeconds, AttackerId);
        }

        void ServerHang(Vector2[] corners, Vector3 at, float seconds, ulong author)
        {
            ushort id = HangingRune.NextId();
            HangingRune.Spawn(id, corners, at, seconds, author);
            HangClientRpc(id, corners, at, NetworkManager.ServerTime.Time + seconds, author);
        }

        [ClientRpc]
        void HangClientRpc(ushort id, Vector2[] corners, Vector3 at, double until, ulong author)
        {
            if (IsServer) return;
            // By the clock that runs ahead by the way to the server: reached for at the last moment here, it is
            // still there when the server hears of it.
            float left = Mathf.Min((float)(until - NetworkManager.LocalTime.Time), SpellTiers.HangSeconds);
            if (left > 0.1f) HangingRune.Spawn(id, corners, at, left, author);
        }

        /// <summary>Server: the rune this player took last, in case it is let go of untouched.</summary>
        HangingRune.Memory takenRune;

        /// <summary>
        /// Owner: takes a rune out of the air. On the server the answer is known at once; elsewhere it is taken
        /// for granted, and GestureCaster.RuneRefused comes if it was not to be.
        /// </summary>
        public bool OwnerTake(HangingRune r)
        {
            if (!IsSpawned) return false;
            if (IsServer) return ServerTake(r.Id);
            TakeServerRpc(r.Id);
            r.Taken();
            return true;
        }

        [ServerRpc]
        void TakeServerRpc(ushort id) { if (!ServerTake(id)) RefuseClientRpc(id, ToOwner()); }

        /// <summary>First come. A little further and a little later than on the taker's own machine, for the way here.</summary>
        bool ServerTake(ushort id)
        {
            HangingRune r = HangingRune.Find(id);
            if (r == null || !r.StillHere(IsOwner ? 0f : 0.25f) || health.IsDead || !r.InReach(transform, IsOwner ? 0f : 2.5f)) return false;
            takenRune = r.Remember();
            r.Taken();
            BroadcastRuneGone(id, false);
            return true;
        }

        [ClientRpc]
        void RefuseClientRpc(ushort id, ClientRpcParams p = default) { if (IsOwner) caster.RuneRefused(id); }

        /// <summary>Server: one is gone from the air -- taken up, or broken by a spell.</summary>
        public void BroadcastRuneGone(ushort id, bool broken) { if (IsServer) RuneGoneClientRpc(id, broken); }

        [ClientRpc]
        void RuneGoneClientRpc(ushort id, bool broken)
        {
            if (IsServer) return;
            HangingRune r = HangingRune.Find(id);
            if (r == null) return;
            if (broken) r.Shatter(); else r.Taken();
        }

        /// <summary>Owner: let go of again with nothing added to it.</summary>
        public void OwnerPutBack()
        {
            if (!IsSpawned) return;
            if (IsServer) ServerPutBack(); else PutBackServerRpc();
        }

        [ServerRpc]
        void PutBackServerRpc() { ServerPutBack(); }

        void ServerPutBack()
        {
            HangingRune.Memory was = takenRune;
            takenRune = new HangingRune.Memory();
            // its time ran on meanwhile, and its author may have left another by now
            float left = was.Until - Time.time;
            if (was.Corners == null || left < 0.1f || HangingRune.HasOne(was.Author)) return;
            ServerHang(was.Corners, was.At, left, was.Author);
        }

        // ---------------------------------------------------------------- casting

        /// <summary>
        /// Owner: a spell leaves the hand. It appears at once on this machine, so the caster never feels
        /// the network; the server makes its own copy, which is the one that actually hits anybody, and
        /// everyone else gets a copy to watch.
        /// </summary>
        public void RequestCast(CastData data)
        {
            caster.SpawnCast(data, IsServer);
            if (IsServer) CastClientRpc(data); else CastServerRpc(data);
        }

        [ServerRpc]
        void CastServerRpc(CastData data)
        {
            caster.SpawnCast(data, true);
            CastClientRpc(data);
        }

        [ClientRpc]
        void CastClientRpc(CastData data)
        {
            // the owner already made theirs, and the server's is the real one
            if (IsOwner || IsServer) return;
            caster.SpawnCast(data, false);
        }

        /// <summary>Server: a patch landed. Everyone else gets one to see and to be slid or thrown by.</summary>
        public void BroadcastZone(Vector3 at, GroundEffect effect, float radius, float lifetime, float strength,
                                  Color colour, Vector3 ovalAxis = default(Vector3), float ovalAcross = 1f)
        {
            if (!IsServer) return;
            ZoneClientRpc(at, effect, radius, lifetime, strength, colour, ovalAxis, ovalAcross);
        }

        [ClientRpc]
        void ZoneClientRpc(Vector3 at, GroundEffect effect, float radius, float lifetime, float strength,
                           Color colour, Vector3 ovalAxis, float ovalAcross)
        {
            if (IsServer) return;
            // owned by this player on every machine, so the two-patch limit takes away the same one everywhere
            SpellZone.Spawn(at, effect, radius, lifetime, strength, colour, false, Health.NoAttacker, AttackerId,
                            ovalAxis, ovalAcross);
        }

        /// <summary>
        /// Server: a patch turned into another -- fire and ice into water, a fire fanned by air. Everyone
        /// takes their own copy of the old one away and puts down the new one, owned by the same player.
        /// </summary>
        public void BroadcastReplace(Vector3 oldCentre, GroundEffect oldKind, Vector3 at, GroundEffect kind,
                                     float radius, float lifetime, float strength, Color colour, ulong zoneOwner,
                                     bool fanned)
        {
            if (!IsServer) return;
            ReplaceClientRpc(oldCentre, oldKind, at, kind, radius, lifetime, strength, colour, zoneOwner, fanned);
        }

        [ClientRpc]
        void ReplaceClientRpc(Vector3 oldCentre, GroundEffect oldKind, Vector3 at, GroundEffect kind,
                              float radius, float lifetime, float strength, Color colour, ulong zoneOwner, bool fanned)
        {
            if (IsServer) return;
            SpellZone old = SpellZone.Find(oldCentre, oldKind);
            if (old != null) old.Remove();
            if (kind == GroundEffect.None) return;
            SpellZone z = SpellZone.Spawn(at, kind, radius, lifetime, strength, colour, false, Health.NoAttacker, zoneOwner);
            if (fanned) z.MarkFanned();
        }

        /// <summary>
        /// Server: air blew one of the fire patches away as a wave. Everyone takes the patch away and runs
        /// their own copy of the wave -- to look at; only the server's burns and shoves.
        /// </summary>
        public void BroadcastFireWave(Vector3 fireCentre, Vector3 from, Vector3 wind, float burnPerSecond, ulong burnsFor)
        {
            if (!IsServer) return;
            FireWaveClientRpc(fireCentre, from, wind, burnPerSecond, burnsFor);
        }

        [ClientRpc]
        void FireWaveClientRpc(Vector3 fireCentre, Vector3 from, Vector3 wind, float burnPerSecond, ulong burnsFor)
        {
            if (IsServer) return;
            SpellZone fire = SpellZone.Find(fireCentre, GroundEffect.Burn);
            if (fire != null) fire.Remove();
            // whose fire it is, so the copy here leaves that player's teammates out of the picture too
            FireWave.Spawn(from, wind, burnPerSecond, burnsFor, false);
        }

        /// <summary>Server: this player's lightning ran through an ice patch. Everyone sees it happen.</summary>
        public void BroadcastCharge(Vector3 iceCentre, Vector3 struck, Vector3[] victims)
        {
            if (!IsServer) return;
            ChargeClientRpc(iceCentre, struck, victims);
        }

        [ClientRpc]
        void ChargeClientRpc(Vector3 iceCentre, Vector3 struck, Vector3[] victims)
        {
            if (IsServer) return;
            SpellZone ice = SpellZone.ConductorAt(iceCentre);
            if (ice != null) ice.ShowDischarge(struck, new List<Vector3>(victims));
            else foreach (Vector3 v in victims) ChargeArc.Spawn(struck, v);
        }

        /// <summary>Server: an ice wall standing at <paramref name="centre"/> was hit and shatters, everywhere.</summary>
        public void BroadcastIceWallBreak(Vector3 centre)
        {
            if (!IsServer) return;
            IceWallBreakClientRpc(centre);
        }

        [ClientRpc]
        void IceWallBreakClientRpc(Vector3 centre)
        {
            if (IsServer) return;
            IceWall wall = IceWall.Find(centre);
            if (wall != null) wall.Shatter();
        }

        /// <summary>
        /// Server: this player's air sent the ice wall standing at <paramref name="centre"/> sliding. Everyone
        /// runs their own copy of the slide to look at; only the server's hits anybody.
        /// </summary>
        public void BroadcastIceWallRam(Vector3 centre, Vector3 heading, int airTier)
        {
            if (!IsServer) return;
            IceWallRamClientRpc(centre, heading, (byte)airTier);
        }

        [ClientRpc]
        void IceWallRamClientRpc(Vector3 centre, Vector3 heading, byte airTier)
        {
            if (IsServer) return;
            IceWall wall = IceWall.Find(centre);
            if (wall != null) wall.StartRam(heading, airTier, AttackerId, transform);
        }

        /// <summary>Server: this player's barrier took a hit; this much of it is left.</summary>
        public void BroadcastBarrierWear(float fraction)
        {
            if (!IsServer) return;
            BarrierWearClientRpc(fraction);
        }

        [ClientRpc]
        void BarrierWearClientRpc(float fraction)
        {
            if (IsServer) return;
            CastShield shield = CastShield.Of(AttackerId);
            if (shield != null) shield.SetWear(fraction);
        }

        // ---------------------------------------------------------------- server -> the body's owner

        ClientRpcParams ToOwner()
        {
            return new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } } };
        }

        public void SendImpulse(Vector3 impulse, bool canSlam = false) { if (IsServer) ImpulseClientRpc(impulse, canSlam, ToOwner()); }

        // ---- wall slam: the owner's body hits the wall, the server deals the damage ----
        ulong lastShovedBy = Health.NoAttacker;
        float lastShovedAt = -99f;

        /// <summary>Server: an air shove from <paramref name="by"/> just landed on this player.</summary>
        public void MarkShoved(ulong by)
        {
            lastShovedBy = by;
            lastShovedAt = Time.time;
        }

        /// <summary>Owner: the shove ended in a wall.</summary>
        public void ReportSlam()
        {
            if (IsServer) ServerSlam(); else SlamServerRpc();
        }

        [ServerRpc]
        void SlamServerRpc() { ServerSlam(); }

        void ServerSlam()
        {
            // only a slam that follows a real air shove, so a client cannot hurt itself on cue for nothing
            if (Time.time - lastShovedAt > Gestures.SpellTiers.SlamWindow + 0.5f) return;
            health.TakeDamage(Gestures.SpellTiers.SlamDamage, lastShovedBy, DamageCause.Slam);
            lastShovedAt = -99f;
        }
        public void SendSlow(float multiplier, float duration) { if (IsServer) SlowClientRpc(multiplier, duration, ToOwner()); }
        public void SendLaunch(float upSpeed) { if (IsServer) LaunchClientRpc(upSpeed, ToOwner()); }
        public void SendInterrupt(bool locksSchool, bool byFoe) { if (IsServer) InterruptClientRpc(locksSchool, byFoe, ToOwner()); }
        public void SendStagger() { if (IsServer) StaggerClientRpc(ToOwner()); }
        public void SendToss(Vector3 along, float upSpeed) { if (IsServer) TossClientRpc(along, upSpeed, ToOwner()); }
        public void SendSlide(Vector3 push) { if (IsServer) SlideClientRpc(push, ToOwner()); }

        [ClientRpc]
        void SlideClientRpc(Vector3 push, ClientRpcParams p = default) { if (IsOwner) motor.Slide(push); }

        [ClientRpc]
        void ImpulseClientRpc(Vector3 impulse, bool canSlam, ClientRpcParams p = default)
        {
            // the server already holds who shoved; the owner only needs to know that a wall would count
            if (IsOwner) motor.AddImpulse(impulse, canSlam ? OwnerClientId : Health.NoAttacker);
        }

        [ClientRpc]
        void SlowClientRpc(float multiplier, float duration, ClientRpcParams p = default) { if (IsOwner) motor.ApplySlow(multiplier, duration); }

        [ClientRpc]
        void LaunchClientRpc(float upSpeed, ClientRpcParams p = default) { if (IsOwner) motor.Launch(upSpeed); }

        [ClientRpc]
        void InterruptClientRpc(bool locksSchool, bool byFoe, ClientRpcParams p = default) { if (IsOwner) caster.Interrupt(locksSchool, byFoe); }

        [ClientRpc]
        void StaggerClientRpc(ClientRpcParams p = default) { if (IsOwner) caster.Staggered(); }

        [ClientRpc]
        void TossClientRpc(Vector3 along, float upSpeed, ClientRpcParams p = default) { if (IsOwner) motor.Toss(along, upSpeed); }

        // ---------------------------------------------------------------- dying

        void OnHealthChanged(float current, float max)
        {
            ApplyAlive(current > 0f);
        }

        void OnDied()
        {
            DiedAt = Time.time;
            WorldPopups.Word(transform, "DOWN", new Color(1f, 0.4f, 0.35f));

            if (!IsServer) return;

            Deaths.Value++;
            PlayerNet killer = Find(health.LastAttacker);
            bool scored = killer != null && killer != this;
            if (scored)
            {
                killer.Kills.Value++;
                MatchDirector.Scored(killer);
            }
            KillFeedClientRpc(scored ? killer.DisplayName : "", scored ? killer.Team.Value : Teams.None, scored ? killer.NetworkObjectId : 0UL,
                              DisplayName, Team.Value, NetworkObjectId, (byte)health.LastCause);
            StartCoroutine(RespawnLater());
        }

        /// <summary>Who killed whom and with what, on every screen; who they are, so yours stand out.</summary>
        [ClientRpc]
        void KillFeedClientRpc(string killer, int killerTeam, ulong killerId, string victim, int victimTeam, ulong victimId, byte cause)
        {
            ulong me = Local != null ? Local.NetworkObjectId : ulong.MaxValue;
            KillFeed.Report(killer, killerTeam, victim, victimTeam, (DamageCause)cause,
                                killer.Length > 0 && killerId == me, victimId == me);
        }

        IEnumerator RespawnLater()
        {
            yield return new WaitForSeconds(respawnSeconds);
            if (!IsSpawned) yield break;

            ServerRespawnAt(MatchDirector.PickSpawn(this));
        }

        /// <summary>Server: back to full health at <paramref name="spawn"/> (or where they are, if none).</summary>
        public void ServerRespawnAt(Transform spawn)
        {
            if (!IsServer || !IsSpawned) return;
            Vector3 at = spawn != null ? spawn.position : transform.position;
            float yaw = spawn != null ? spawn.eulerAngles.y : transform.eulerAngles.y;

            health.ResetToFull();
            RespawnClientRpc(at, yaw, ToOwner());
        }

        /// <summary>
        /// Somebody reached the kill limit: the result on every screen, hands off until the next match (or
        /// the way back to the lobby). <paramref name="team"/> is the winning side in a team game, else 0.
        /// </summary>
        [ClientRpc]
        public void MatchWonClientRpc(string winner, string score, int team)
        {
            ArenaHud.ShowWinner(winner, score, team, MatchDirector.IntermissionSeconds);
            GameInput.MatchOverUntil = Time.time + MatchDirector.IntermissionSeconds;
        }

        [ClientRpc]
        void RespawnClientRpc(Vector3 at, float yaw, ClientRpcParams p = default)
        {
            if (!IsOwner) return;
            motor.TeleportTo(at, yaw);
            if (netTransform != null) netTransform.Teleport(at, yaw);

            if (IsBot) return;
            ThirdPersonCamera cam = FindObjectOfType<ThirdPersonCamera>();
            if (cam != null) cam.SetTarget(transform, yaw);
        }

        /// <summary>
        /// A dead player falls where they stood (PlayerAnimation plays the death) and lies there until
        /// the respawn -- but without a collider, so the body does not block a doorway. Spells still stop on
        /// it (they hit the bones, Hurtbox) and do nothing to it: see Projectile.Impact.
        /// </summary>
        void ApplyAlive(bool alive)
        {
            if (body != null) body.enabled = alive;
            if (!alive && caster != null) caster.LoseSteady();
            if (IsOwner && !IsBot) GameInput.LocalDead = !alive;
        }

        public static PlayerNet Find(ulong clientId)
        {
            if (clientId == Health.NoAttacker) return null;
            foreach (PlayerNet p in All) if (p.AttackerId == clientId) return p;
            return null;
        }
    }
}
