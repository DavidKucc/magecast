namespace MageCast.Gestures
{
    /// <summary>Which global cooldown a spell shares: attacks, defences, and the special ones (the portal, to come).</summary>
    public enum SpellRole { Offensive, Defensive, Special }

    /// <summary>
    /// How well a spell was drawn, as the three tiers it shows: I (Weak), II (Clean), III (Perfect).
    ///
    /// Tiers add what a spell DOES, not just how hard it hits -- the damage itself only goes up a little with
    /// the tier (Power). Tier I is the plain spell: its hit and nothing else, no patch, no bounce. Tier II
    /// is the spell as designed. Tier III adds one thing on top that the opponent can see coming, since
    /// the tier is shown over the caster's head.
    ///
    ///            I            II                                   III
    ///   fire     damage       + burning, patch, wall bounce        + explosion around the hit
    ///   ice      damage       + slow, patch                        + frozen in place (can still draw)
    ///   light.   damage       + jumps to the nearest other target, + the patch under whoever it hit
    ///                           into the floor: a shock patch
    ///   air      shove        + updraft patch; blows fire away     + air bomb in a patch: pulls in
    ///                           as a wave, blows people over ice;    an ice wall slides further and
    ///                           sends an ice wall sliding            freezes whoever it hits
    ///   barrier  wall         bigger, tougher wall                 dome around you, your spells pass
    ///
    /// Every air hit interrupts drawing, at every tier.
    ///
    /// Tier III does not keep: held for more than TopTierHold seconds it falls to tier II. Otherwise
    /// the best play would be drawing behind cover until a III comes out and walking around with it,
    /// and the risk of the game lives in drawing under pressure.
    /// </summary>
    public static class SpellTiers
    {
        public const float TopTierHold = 4f;

        /// <summary>
        /// A spell's own damage and shove times this, by tier. One number a tier: how big the rune was drawn,
        /// or how neat within its tier, changes nothing (David, 23 Dec 2026). They are what the middle of each
        /// tier was worth while neatness still moved them (0.8-1.2x and 0.7-1.3x), so nothing got stronger or
        /// weaker by it: fire 24 / 26 / 28 on a hit.
        /// </summary>
        public static readonly float[] Power = { 0f, 1f, 1.1f, 1.18f };
        public static readonly float[] Push = { 0f, 1f, 1.15f, 1.27f };

        // Every element's own cooldown: a spell of the same element cannot be made again until this long
        // after the last one was sent. A rune of it finished sooner makes nothing (NOT READY) and the
        // drawing was wasted -- watch the bar. Within QueueWindow of the end it does make its spell.
        // The other elements are free. (2 s until 13 Oct, raised with the global cooldown.)
        public const float ElementCooldown = 2.5f;

        // The global cooldown, as in WoW, one per kind of spell: after sending an attack, no other
        // attack can be SENT for this long, whatever its element. Drawing is free meanwhile -- the next
        // rune is drawn during the pause and sent as it ends. With five elements on separate cooldowns
        // there was always something ready, and six players found the best play was to fire whatever
        // came up. A barrier is on its own clock: defence never waits for the rhythm of attack.
        // (1.3 s until 13 Oct; 1.5 is WoW's.)
        public const float GlobalCooldown = 1.5f;

        /// <summary>
        /// A send clicked this close to the end of a cooldown goes off by itself when it ends (WoW's spell
        /// queue window), so the rhythm does not punish a click a moment early, or a ping.
        /// </summary>
        public const float QueueWindow = 0.4f;

        /// <summary>
        /// Interrupted mid-rune (air, a shock patch): the element that could already be read from what was
        /// drawn is locked for this long -- WoW's school lockout. Read too early to tell, nothing is locked.
        /// </summary>
        public const float SchoolLock = 3.5f;

        // Steady hands: throw a rune away (RMB) and have an enemy's interrupt land on you within BaitWindow -- it
        // was meant for that rune -- and the next rune you begin within SteadySeconds cannot be knocked out of
        // your hand: not by air, not by an earth III, not by a shock patch. Once, for that one rune. So an
        // interrupt can be baited, as in WoW (Precognition); the answer to it is to wait and see.
        /// <summary>From the rune thrown away to the hit: a flight of 10-12 m and a moment to make up one's mind.</summary>
        public const float BaitWindow = 0.8f;
        public const float SteadySeconds = 4f;

        // A rune let go of half drawn hangs where it was being drawn, and whoever gets to it can finish it
        // (HangingRune). Long enough to walk to from fighting distance, too short to be kept for later.
        public const float HangSeconds = 4f;
        /// <summary>From how far, over the ground, it can be taken up. Interrupting from the usual 8-12 m, you have to go and get it.</summary>
        public const float HangReach = 7f;
        /// <summary>How far beside it the crosshair may be, metres.</summary>
        public const float HangAim = 0.75f;
        /// <summary>Its middle, above the feet of whoever let go of it: over the head, so its author has to step back to look at it.</summary>
        public const float HangHeight = 3.4f;
        /// <summary>A spell whose path comes this near to its middle breaks it (plus the spell's own size, up to 0.3 m).</summary>
        public const float HangRadius = 0.55f;

        /// <summary>The role of a spell, by its id (GestureCaster.BarrierId...). Special: the portal, one day.</summary>
        public static SpellRole RoleOf(byte spellId)
        {
            return spellId == GestureCaster.BarrierId ? SpellRole.Defensive : SpellRole.Offensive;
        }

        // Tier I's splash: a fire or ice that lands on the map (floor, wall, barrier) rather than on a
        // person hurts whoever is near, the caster included. The middle gets this share of the hit,
        // falling to nothing at the edge; a barrier or a wall in between stops it. Damage only -- no
        // burning, no slow, no patch -- and it never knocks the tier of what anybody is holding.
        public const float SplashRadius = 2f;
        public const float SplashShare = 0.3f;

        // fire (5 Oct: 4/s for 3 s down to 3/s for 2 s, with the hit itself down to 16)
        public const float BurnPerSecond = 3f;
        public const float BurnSeconds = 2f;
        public const float ExplosionRadius = 2.5f;
        public const float ExplosionShare = 0.5f;        // of the hit's damage, to everyone else in reach
        public const float ExplosionBarrierWear = 1.5f;  // times the usual

        // ice
        public const float FreezeSeconds = 0.6f;

        // lightning
        public const float ChainRange = 6f;
        public const float ChainShare = 0.5f;
        public const float ShockRadius = 2.2f;
        public const float ShockSeconds = 4f;
        /// <summary>Standing in a shock patch, the spell in hand drops a tier every this many seconds (SpellZone).</summary>
        public const float DrainEvery = 1f;

        // air
        // Shoved into a wall: air does no damage itself, but the wall does. Only an air shove counts,
        // only while it is still carrying you this fast, and the stagger is a short stop on the spot.
        public const float SlamDamage = 8f;
        public const float SlamStagger = 0.4f;
        public const float SlamSpeed = 3f;            // m/s of the shove still left: a clean shove slams up to ~2.3 m from a wall
        public const float SlamWindow = 1.5f;         // s after the shove that a slam still counts
        // Your own updraft throws you this fast: 13.3 m/s against the motor's 22 m/s^2 is 4 m up --
        // a tower roof or a bridge. Everyone else's throws you the usual 2 m.
        public const float UpdraftSelfLaunch = 13.3f;
        public const float BombReachBeyondPatch = 1.5f;
        public const float BombLift = 6.5f;              // m/s up; with the motor's gravity, ~0.6 s in the air
        /// <summary>From the air landing in the patch to the bang: the time to get out of reach.</summary>
        public const float BombDelay = 0.4f;

        // Air into an ice wall (from tier II): the wall is not shattered where it stands but sent sliding
        // down the wind, and whoever is in its way is hit by the ice -- air's damage comes from what it
        // moves, as with a wall slam. The hit grows with how far the wall has come: none at all in the
        // first metre, the full one from RamFullAfter on. So whoever is right behind their own wall is
        // shoved out of cover and slowed, not punished for having built it (14 Nov, David: "or nobody
        // will make a wall"); the full hit is for somebody the wall had room to run at.
        /// <summary>How far the wall slides, by the air's tier (index 1-3). Tier I only breaks it, as any spell does.</summary>
        public static readonly float[] RamReach = { 0f, 0f, 5f, 8f };
        public const float RamSpeed = 10f;            // m/s
        public const float RamDamage = 20f;           // at full run
        public const float RamNoDamageWithin = 1f;    // m slid
        public const float RamFullAfter = 5f;         // m slid
        public const float RamPush = 9f;              // m/s, down the wind with a little lift
        public const float RamSlow = 0.5f;            // the ice's slow, for RamSlowSeconds; an air III freezes instead (FreezeSeconds)
        public const float RamSlowSeconds = 1.2f;

        /// <summary>The share of RamDamage a wall deals after sliding <paramref name="slid"/> metres.</summary>
        public static float RamShare(float slid)
        {
            float share = (slid - RamNoDamageWithin) / (RamFullAfter - RamNoDamageWithin);
            return share < 0f ? 0f : share > 1f ? 1f : share;
        }

        // Vortex: air aimed at the floor close in front of you (the ice wall's reach) does not fly but
        // stands there as a spinning column for a moment. It stops nothing and nobody; a fire, ice or air
        // shot that flies into it is carried round and thrown out another way -- always the same way
        // round, by an angle the tier decides, and from then on it is the vortex's caster's shot. At III
        // it goes back to where it was thrown from. Lightning is too fast for it and a lobbed stone too
        // heavy. Its caster's shots are turned like anybody's: nobody shoots through their own vortex.
        public const float VortexRadius = 1.5f;
        public const float VortexHeight = 3.5f;
        /// <summary>By tier (index 1-3): how long it spins, and how far round it turns a shot (180: back where it came from).</summary>
        public static readonly float[] VortexSeconds = { 0f, 1.2f, 1.6f, 2f };
        public static readonly float[] VortexTurn = { 0f, 60f, 120f, 180f };
        /// <summary>How tight the turn is, m: a shot swings round inside the column, not out of it.</summary>
        public const float VortexTurnRadius = 0.6f;
        /// <summary>A fire that went through a vortex comes out fanned: this much bigger, this much harder.</summary>
        public const float FannedSize = 1.3f;
        public const float FannedDamage = 1.2f;

        // Leap: air aimed at the floor under your own feet (closer than LeapReach) throws you instead of
        // flying. Standing still, straight up; moving, lower and further the way you were going. The
        // arc is a jump's -- steered only a little, and a ledge at the top of it can be grabbed.
        public const float LeapReach = 1.6f;
        /// <summary>Slower than this (m/s) counts as standing: the leap goes straight up.</summary>
        public const float LeapMoving = 1.2f;
        /// <summary>By tier (index 1-3). Standing: up-speed against the motor's 22 m/s^2 -- 2.6 m, 4 m, 4 m.</summary>
        public static readonly float[] LeapUp = { 0f, 10.7f, 13.3f, 13.3f };
        /// <summary>Moving: up 2 m, 2.4 m, 2.4 m and along at LeapAlong -- about 5, 7 and 9 m over the ground.</summary>
        public static readonly float[] LeapRunUp = { 0f, 9.4f, 10.3f, 10.3f };
        public static readonly float[] LeapAlong = { 0f, 6.5f, 8.5f, 11f };

        // ice wall: ice aimed at the floor this close in front of you (from your feet) rises as a wall of
        // ice instead of flying -- cover that one hit shatters, gone in a few seconds anyway. See IceWall.
        public const float IceWallReach = 4.5f;
        /// <summary>Never closer than this, or it would come up through its caster.</summary>
        public const float IceWallMinDistance = 1.6f;
        /// <summary>How far below your feet the floor may be -- off a wall top, onto the ground under it.</summary>
        public const float IceWallDrop = 8f;
        public const float IceWallSeconds = 6f;
        public const float IceWallThickness = 0.7f;
        /// <summary>By tier (index 1-3): a tier I wall covers you crouched, a III a little more than standing.</summary>
        public static readonly float[] IceWallWidth = { 0f, 2.0f, 2.8f, 3.4f };
        public static readonly float[] IceWallHeight = { 0f, 1.7f, 2.3f, 2.6f };

        // fire line: fire aimed at the floor this close in front of you (the ice wall's reach) lays a line
        // of fire across the way instead of flying. It stops nothing; walking through it sets you burning
        // like a tier II hit, again every FireLineReburn seconds you stay. See FireLine.
        public const float FireLineSeconds = 4f;
        public const float FireLineWidth = 0.8f;
        public const float FireLineFlameHeight = 1.8f;
        public const float FireLineReburn = 1f;
        /// <summary>By tier (index 1-3).</summary>
        public static readonly float[] FireLineLength = { 0f, 3f, 4.5f, 6f };

        // water: ice thrown through a fire line comes out as water -- the ice's hit, no slow, and whoever it
        // hits is wet for WetSeconds. Lightning into somebody wet strikes this many times as hard (and dries
        // them); fire on somebody wet only steams. See Wet.
        public const float WetSeconds = 4f;
        public const float WetShockMultiplier = 2f;
        /// <summary>Wet feet on an ice patch -- walked onto, or laid under them -- freeze to it for this long.</summary>
        public const float WetFreezeSeconds = 1.5f;

        // earth: a boulder thrown up and over (GestureCaster.Lob), landing where you aim with a blast round
        // it. LobRise above the straight line to the target: at 10 m on the flat that is about a second in
        // the air and 2 m over the floor at the top -- over cover, and slow enough to be seen coming.
        public const float LobRise = 40f;
        public const float LobGravity = 18f;
        public const float LobMaxSpeed = 28f;
        /// <summary>Thrown at nothing (the sky), it comes down this far along the aim.</summary>
        public const float LobReach = 24f;
        /// <summary>
        /// The blast where it lands: reach, and the share of the hit for everyone in it but whoever it
        /// struck. The spikes it leaves (tier II on) cover the same ground, and the ring that warns of it
        /// is drawn that size -- one circle for all three (19 Oct: the patch and the blast were different
        /// sizes, and at III the spikes looked smaller than the ring).
        /// </summary>
        public const float QuakeRadius = 2f;
        public const float QuakeRadiusIII = 2.8f;
        public const float QuakeShare = 0.55f;
        /// <summary>Everyone in the blast is thrown up a little, this fast; at tier III they are knocked off their feet this long.</summary>
        public const float QuakeLift = 3.5f;
        /// <summary>...and pushed out from the middle this fast (at the middle; nothing at the edge).</summary>
        public const float QuakePush = 2.5f;
        public const float QuakeStagger = 0.5f;
        /// <summary>Mud (earth into water): walking at this share of your speed while in it. (Earth's own patch is a fence: StoneFence.)</summary>
        public const float MudSlow = 0.45f;
        public const float MudSeconds = 8f;
        /// <summary>Earth into fire: magma burns this much harder than the fire did, and for MagmaSeconds.</summary>
        public const float MagmaBurn = 1.6f;
        public const float MagmaSeconds = 7f;

        // barrier -- since 14 Oct the strong, lasting cover (the ice wall is the quick, fragile one):
        // 50 % more durability and 8 s instead of 6, the dome 6 s instead of 4.5
        public const float WallSeconds = 8f;
        public const float WallWidthII = 1.35f;
        public const float WallHeightII = 1.15f;
        public const float WallDurabilityI = 0.8f;
        public const float WallDurabilityII = 1.4f;
        public const float DomeRadius = 2.1f;
        public const float DomeSeconds = 6f;
        public const float DomeDurability = 1.6f;

        public static int Of(CastQuality q)
        {
            switch (q)
            {
                case CastQuality.Perfect: return 3;
                case CastQuality.Clean: return 2;
                default: return 1;
            }
        }

        public static string Roman(int tier)
        {
            return tier >= 3 ? "III" : tier == 2 ? "II" : "I";
        }
    }
}
