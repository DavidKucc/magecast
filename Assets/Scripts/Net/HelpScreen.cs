using System.Collections.Generic;
using MageCast.Gestures;
using UnityEngine;

namespace MageCast
{
    /// <summary>
    /// How to play, in the game itself: the controls, the rules, every spell with its rune and tiers, and what the
    /// spells do to each other. Shown rather than told: the runes draw themselves (HelpRunes) and next to every rule
    /// that can be seen runs a short loop of it, filmed in the game (HelpClips; HelpFilm in the editor makes them).
    /// Opened from the main menu and from the Esc menu; drawn from here so the two cannot differ.
    ///
    /// In Czech, for the people testing it. The numbers are the game's own (SpellTiers), so the page
    /// cannot promise something the game no longer does.
    /// </summary>
    public static class HelpScreen
    {
        public static bool Open;

        static float escapedAt = -1f;

        /// <summary>The help has just been closed with Esc: that press is used up, though Update still sees the key go down.</summary>
        public static bool TookEscape { get { return Time.unscaledTime - escapedAt < 0.2f; } }

        static int tab, spell;
        static Vector2 scroll;
        static GUIStyle heading, body, tabStyle, name, small, close;
        static readonly string[] Tabs = { "Ovládání", "Pravidla", "Kouzla", "Kombinace" };

        /// <summary>Damage as it lands: the spell's number times Health.DamageScale.</summary>
        static string Dmg(float amount)
        {
            return (amount * Combat.Health.DamageScale).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>One thing shown: the clip, a badge or a title over it, and what to say about it.</summary>
        class Card
        {
            public string Clip, Badge, Title, Text;
            /// <summary>What goes into a combination: at most two runes.</summary>
            public string First, Second;
            public Color FirstColour, SecondColour;
        }

        class SpellInfo
        {
            public string Rune, Name, Czech, Basics;
            public Color Colour;
            public Card[] Cards;
        }

        static readonly Color Fire = new Color(1f, 0.45f, 0.15f), Ice = new Color(0.55f, 0.85f, 1f), Bolt = new Color(1f, 0.9f, 0.35f),
                              Air = new Color(0.8f, 0.95f, 0.9f), Earth = new Color(0.85f, 0.62f, 0.38f), Ward = new Color(1f, 0.85f, 0.4f),
                              Water = new Color(0.35f, 0.62f, 1f);

        static readonly SpellInfo[] Spells =
        {
            new SpellInfo { Rune = GestureTemplates.Kenaz, Name = "FIRE", Czech = "Kenaz (pochodeň) - oheň", Colour = Fire,
                Basics = Dmg(16f) + " poškození, 26 m/s (tier I 34 m/s). Běžný útok.",
                Cards = new[]
                {
                    new Card { Clip = "fire_1", Badge = "I", Text = "Zásah, rychlejší let. Dopad na zem, zeď nebo bariéru zraní každého do " + SpellTiers.SplashRadius + " m (i tebe)." },
                    new Card { Clip = "fire_2", Badge = "II", Text = "+ hoření na zasaženém (" + Dmg(SpellTiers.BurnPerSecond) + "/s na " + SpellTiers.BurnSeconds +
                               " s), hořící plocha na zemi, jednou se odrazí od zdi." },
                    new Card { Clip = "fire_3", Badge = "III", Text = "+ výbuch: všichni do " + SpellTiers.ExplosionRadius + " m kromě zasaženého dostanou polovinu zásahu - i ty, když stojíš blízko." },
                    new Card { Clip = "fire_line", Badge = "LINE", Text = "Zamiř na zem do " + SpellTiers.IceWallReach + " m před sebe: místo střely ohnivá čára napříč na " + SpellTiers.FireLineSeconds +
                               " s. Nic nezastaví, ale kdo jí projde, hoří. Mokrého nezapálí, jen zasyčí a vysuší ho." }
                } },
            new SpellInfo { Rune = GestureTemplates.Laguz, Name = "ICE", Czech = "Laguz (voda) - led", Colour = Ice,
                Basics = Dmg(22f) + " poškození, 17 m/s (tier I 24 m/s). Pomalý a tlustý, dá se uhnout. Zasažený se vždy zpomalí.",
                Cards = new[]
                {
                    new Card { Clip = "ice_1", Badge = "I", Text = "Zásah se zpomalením, rychlejší let. Dopad na zem, zeď nebo bariéru zraní každého do " + SpellTiers.SplashRadius + " m (i tebe)." },
                    new Card { Clip = "ice_2", Badge = "II", Text = "+ kluzká ledová plocha na zemi." },
                    new Card { Clip = "ice_3", Badge = "III", Text = "+ zmrazí na " + SpellTiers.FreezeSeconds + " s: nehne se ani neskočí, kreslit ale může." },
                    new Card { Clip = "ice_wall", Badge = "WALL", Text = "Zamiř na zem do " + SpellTiers.IceWallReach + " m před sebe: vyrazí ledová stěna. První zásah ji roztříští, po " +
                               SpellTiers.IceWallSeconds + " s roztaje, oheň z ní nechá vodu." }
                } },
            new SpellInfo { Rune = GestureTemplates.Sowulo, Name = "LIGHTNING", Czech = "Sowulo (slunce) - blesk", Colour = Bolt,
                Basics = Dmg(12f) + " poškození, 44 m/s (tier I 52 m/s). Skoro se nedá uhnout.",
                Cards = new[]
                {
                    new Card { Clip = "bolt_1", Badge = "I", Text = "Zásah, rychlejší let." },
                    new Card { Clip = "bolt_2", Badge = "II", Text = "+ přeskočí na nejbližší jiný cíl do " + SpellTiers.ChainRange + " m za polovinu; do země nechá elektrickou plochu." },
                    new Card { Clip = "bolt_3", Badge = "III", Text = "+ elektrická plocha přímo pod zasaženým. Nebere životy, ale kdo v ní stojí, nemůže kreslit a kouzlo v ruce mu každou sekundu spadne o tier." }
                } },
            new SpellInfo { Rune = GestureTemplates.Ehwaz, Name = "AIR", Czech = "Ehwaz (pohyb) - vzduch", Colour = Air,
                Basics = "Žádné poškození, nikdy. Odhodí a vždycky přeruší kreslení. Co dělá s plochami a stěnami, je v Kombinacích.",
                Cards = new[]
                {
                    new Card { Clip = "air_1", Badge = "I", Text = "Odhoz, rychlejší let. Kdo po odhozu narazí do zdi (do ~2 m od ní), dostane " + Dmg(SpellTiers.SlamDamage) + " a na " +
                               SpellTiers.SlamStagger + " s se zastaví." },
                    new Card { Clip = "air_2", Badge = "II", Text = "+ updraft na zemi: vyhodí toho, kdo na něj vstoupí. Tebe až na 4 m - na střechu nebo most." },
                    new Card { Clip = "combo_bomb", Badge = "III", Text = "+ dopadne-li do jakékoli plochy: vzduchová bomba. Všechny v ní a do " + SpellTiers.BombReachBeyondPatch +
                               " m od ní hodí do jejího středu (i tebe), po " + SpellTiers.BombDelay + " s." },
                    new Card { Clip = "air_vortex", Badge = "VORTEX", Text = "Zamiř na zem do " + SpellTiers.IceWallReach + " m před sebe: vír na " + SpellTiers.VortexSeconds[1] + " / " +
                               SpellTiers.VortexSeconds[2] + " / " + SpellTiers.VortexSeconds[3] + " s. Oheň, led a vzduch stočí o " + SpellTiers.VortexTurn[1] + "° / " + SpellTiers.VortexTurn[2] +
                               "° / zpátky (tier I / II / III) a střela patří tomu, kdo vír postavil. Blesk a kámen projdou." },
                    new Card { Clip = "air_leap", Badge = "LEAP", Text = "Zamiř pod vlastní nohy: odpálí tě. Ve stoje rovnou nahoru (až 4 m), se směrem na klávesách nižším a delším obloukem tím směrem (asi 5 / 7 / 9 m)." }
                } },
            new SpellInfo { Rune = GestureTemplates.Thurisaz, Name = "EARTH", Czech = "Thurisaz (trn) - země", Colour = Earth,
                Basics = Dmg(20f) + " poškození. Hozený obloukem přes krytí: dopadne tam, kam míříš (na 10 m asi za sekundu). " +
                         "Od hodu je na zemi vidět kruh, kam spadne - vidí ho všichni a dá se mu utéct.",
                Cards = new[]
                {
                    new Card { Clip = "earth_1", Badge = "I", Text = "Kámen s otřesem do " + SpellTiers.QuakeRadius + " m: kdo v něm stojí, dostane až " + Mathf.RoundToInt(SpellTiers.QuakeShare * 100f) +
                               " % zásahu (i ty) a vyhodí ho to kousek do vzduchu. Zeď nebo bariéra kryje, jen když je za ní celý." },
                    new Card { Clip = "earth_2", Badge = "II", Text = "+ kamenná ohrada na 6 s po okraji otřesu, když dopadne na zem. Nedá se jí projít, jen přeskočit (při kreslení ne), a zastaví kouzla letící nízko. " +
                               "Na ledu a elektrické ploše ji postaví taky (a plochu rozbije)." },
                    new Card { Clip = "earth_3", Badge = "III", Text = "+ větší otřes (" + SpellTiers.QuakeRadiusIII + " m): srazí každého v něm na " + SpellTiers.QuakeStagger +
                               " s na zem a přeruší kreslení. Přímý zásah postaví ohradu kolem nohou zasaženého." }
                } },
            new SpellInfo { Rune = GestureTemplates.Uruz, Name = "BARRIER", Czech = "Uruz (síla) - bariéra", Colour = Ward,
                Basics = "Zastaví kouzla z obou stran, dokud ji zásahy neprorazí. Jedna na hráče. Silný, vytrvalý kryt - rychlý a křehký je ledová stěna. " +
                         "Oheň na zemi za stěnou ani pod kopulí nepálí.",
                Cards = new[]
                {
                    new Card { Clip = "ward_1", Badge = "I", Text = "Stěna na " + SpellTiers.WallSeconds + " s." },
                    new Card { Clip = "ward_2", Badge = "II", Text = "Větší stěna, vydrží víc." },
                    new Card { Clip = "ward_3", Badge = "III", Text = "Kopule kolem tebe na " + SpellTiers.DomeSeconds + " s. Chodí s tebou, tvoje kouzla pouští ven, cizí zastaví." }
                } }
        };

        static Card Mix(string clip, string title, string text, string first, Color firstColour, string second, Color secondColour)
        {
            return new Card { Clip = clip, Title = title, Text = text, First = first, FirstColour = firstColour, Second = second, SecondColour = secondColour };
        }

        /// <summary>The runes over each say what goes into what.</summary>
        static readonly Card[] Combinations =
        {
            Mix("combo_water", "Oheň a led: voda", "Led do ohně nebo oheň do ledu: na zemi zbude voda, která vede blesk. Oheň hozený do vody uhasne.",
                GestureTemplates.Kenaz, Fire, GestureTemplates.Laguz, Ice),
            Mix("combo_conduct", "Blesk do vody nebo ledu", "Vybije všechny, kdo na ploše stojí. Nejsilnější kombinace ve hře.",
                GestureTemplates.Laguz, Water, GestureTemplates.Sowulo, Bolt),
            Mix("combo_freeze", "Led do vody", "Zamrzne a klouže.", GestureTemplates.Laguz, Water, GestureTemplates.Laguz, Ice),
            Mix("combo_wet", "Led skrz ohnivou čáru: mokrý", "Proletí-li led čárou ohně, je z něj voda: nezpomalí, ale zasažený je " + SpellTiers.WetSeconds + " s mokrý (i ty).",
                GestureTemplates.Kenaz, Fire, GestureTemplates.Laguz, Ice),
            Mix("combo_wetshock", "Blesk do mokrého", SpellTiers.WetShockMultiplier + "x poškození a vysuší ho.", GestureTemplates.Laguz, Water, GestureTemplates.Sowulo, Bolt),
            Mix("combo_wetice", "Mokrý na ledu", "Na ledové ploše na " + SpellTiers.WetFreezeSeconds + " s přimrzne.", GestureTemplates.Laguz, Water, GestureTemplates.Laguz, Ice),
            Mix("combo_wave", "Vzduch II do ohně: ohnivá vlna", "Sfoukne ho. Vlna se 8 m převalí po větru, zapálí a odhodí každého v cestě.",
                GestureTemplates.Kenaz, Fire, GestureTemplates.Ehwaz, Air),
            Mix("combo_slip", "Vzduch II na led", "Rozklouže lidi, kteří na něm stojí.", GestureTemplates.Laguz, Ice, GestureTemplates.Ehwaz, Air),
            Mix("combo_ram", "Vzduch II do ledové stěny", "Nerozbije ji, ale pošle ji " + SpellTiers.RamReach[2] + " m po větru: koho smete, toho odhodí a zpomalí. Čím dál dojela, tím víc bere " +
                "(do " + SpellTiers.RamNoDamageWithin + " m nic, od " + SpellTiers.RamFullAfter + " m plných " + Dmg(SpellTiers.RamDamage) + "). Vzduch III: " + SpellTiers.RamReach[3] +
                " m a smeteného na " + SpellTiers.FreezeSeconds + " s zmrazí.", GestureTemplates.Laguz, Ice, GestureTemplates.Ehwaz, Air),
            Mix("combo_bomb", "Vzduch III do plochy: bomba", "Všechny v ploše a kolem ní hodí do jejího středu. Funguje na každé ploše.", null, Air, GestureTemplates.Ehwaz, Air),
            Mix("air_vortex", "Střela do víru", "Oheň, led a vzduch vír stočí a střela patří tomu, kdo ho postavil. Oheň z něj vyletí větší. Stáčí i tvoje vlastní, žádnou dvakrát.",
                GestureTemplates.Ehwaz, Air, GestureTemplates.Kenaz, Fire),
            Mix("combo_updraft", "Střela přes updraft", "Vzduch II na zemi střely odkloní nahoru. Pomalý led úplně, rychlé jen postrčí.", GestureTemplates.Ehwaz, Air, GestureTemplates.Laguz, Ice),
            Mix("combo_magma", "Země II do ohně: magma", "Pálí víc než oheň a vydrží " + SpellTiers.MagmaSeconds + " s.", GestureTemplates.Kenaz, Fire, GestureTemplates.Thurisaz, Earth),
            Mix("combo_mud", "Země II do vody: bahno", "Kdo jím jde, má " + Mathf.RoundToInt(SpellTiers.MudSlow * 100f) + " % rychlosti.", GestureTemplates.Laguz, Water, GestureTemplates.Thurisaz, Earth)
        };

        /// <summary>Every clip the help asks for.</summary>
        public static IEnumerable<string> Clips
        {
            get
            {
                foreach (SpellInfo s in Spells) foreach (Card k in s.Cards) yield return k.Clip;
                foreach (Card k in Combinations) yield return k.Clip;
                foreach (Section s in Controls) if (s.Clip != null) yield return s.Clip;
                foreach (Section s in Rules) if (s.Clip != null) yield return s.Clip;
            }
        }

        // ---------------------------------------------------------------- the texts

        enum Drawn { Nothing, Runes, Tiers }

        class Section
        {
            public string Heading, Body, Clip;
            public Drawn Picture;
        }

        static readonly Section[] Controls =
        {
            new Section { Heading = "Kouzlo - levé tlačítko", Clip = "ctl_cast", Body =
                "1.  Drž levé tlačítko a nakresli runu. Kamera stojí, jdeš pomaleji a nemůžeš sprintovat ani skákat.\n" +
                "2.  Pusť - kouzlo máš v ruce. Nahoře vlevo vidíš, co a v jakém tieru (I / II / III).\n" +
                "3.  Klikni levým - kouzlo letí tam, kam míříš (hned při stisku).\n\n" +
                "S kouzlem v ruce jen jdeš (70 % rychlosti) a nedá se sprintovat." },
            new Section { Heading = "Zrušení - pravé tlačítko", Clip = "ctl_cancel", Body =
                "Během kreslení zruší rozkreslenou runu.\n\nS kouzlem v ruce ho zahodíš a ruku máš prázdnou." },
            new Section { Heading = "Kouzlo na zem před sebe", Clip = "ctl_place", Body =
                "Led, oheň a vzduch zamířené na zem do " + SpellTiers.IceWallReach + " m před sebe nevyletí, ale postaví se tam: ledová stěna (WALL), ohnivá čára (LINE), vír (VORTEX).\n\n" +
                "Slovo svítí u názvu kouzla a obrys na zemi ukáže předem, kde to bude.\n\n" +
                "Vzduch zamířený pod vlastní nohy tě odpálí (LEAP)." },
            new Section { Heading = "Šplhání", Clip = "ctl_climb", Body =
                "Skoč proti hraně a drž směr k ní - vytáhneš se na cokoli do 2,4 m.\n\nBěhem šplhání nekreslíš; zásah tě shodí dolů." },
            new Section { Heading = "Pohyb", Body =
                "WASD - chůze,  Shift - sprint (stojí staminu: žlutý pruh nad životy),  mezerník - skok\n" +
                "Myš - míření\n" +
                "Kliknutí kolečkem myši - kamera přeskočí přes druhé rameno a kouzla letí z druhé ruky (výchozí je pravá)." },
            new Section { Heading = "Ostatní", Body =
                "Esc - menu (nastavení, nápověda, odchod)\n" +
                "Tab (drž) - tabulka hráčů: zabití, smrti, K/D. Kdo koho čím zabil, je vidět vpravo nahoře.\n" +
                "F6 - schová / ukáže panel kouzel dole\n" +
                "V tréninku: F1-F5 a F8 cvičný cíl pro záznam, F7 přepne rozpoznávání run (čáry a úhly / starý $P)" }
        };

        static readonly Section[] Rules =
        {
            new Section { Heading = "Runy", Picture = Drawn.Runes, Body =
                "Runa se kreslí jedním tahem. Nezáleží, na kterém konci začneš, ani jak je velká. Hra tah rozloží na rovné čáry a porovná jejich " +
                "úhly s runou - každá čára smí být nejvýš 35° vedle. Hotové čáry se hned narovnají.\n" +
                "Špatně nakreslená runa nevyjde (FIZZLE) a další jde začít až po 0,5 s. Krátké cuknutí kreslení zruší." },
            new Section { Heading = "Tiery", Picture = Drawn.Tiers, Body =
                "Čím přesněji runu nakreslíš, tím vyšší tier. Tier mění, co kouzlo dělá (viz Kouzla); poškození samo roste jen málo " +
                "(II " + SpellTiers.Power[2].ToString("0.0#") + "x, III " + SpellTiers.Power[3].ToString("0.0#") + "x).\n" +
                "Tier I je holé kouzlo: nenechá plochu, neodrazí se a s plochou na zemi nic nevytvoří - ale letí rychleji a oheň s ledem " +
                "při dopadu mimo člověka zraní okolí (splash).\n" +
                "Tier III v ruce vydrží 4 s, pak spadne na II. Tier II vydrží napořád." },
            new Section { Heading = "Soupeř tě čte", Clip = "rule_read", Body =
                "Tvoje runa se kreslí nad tvou hlavou a jakmile kouzlo vznikne, objeví se nad tebou i jeho název s tierem (FIRE III).\n\n" +
                "Kreslení tě vystavuje - a soupeř to vidí." },
            new Section { Heading = "Zásah s kouzlem v ruce", Clip = "rule_drop", Body =
                "Když tě cokoli trefí přímým zásahem, tier kouzla v ruce klesne o jeden.\n\nKouzlo s tierem I zmizí." },
            new Section { Heading = "Přerušení a zámek", Clip = "rule_lock", Body =
                "Vzduch, země III a elektrická plocha ti přeruší kreslení.\n\n" +
                "Jde-li z rozkreslené runy už poznat, co to je, ten prvek se ti zamkne na " + SpellTiers.SchoolLock +
                " s (LOCKED). Přerušení moc brzy nezamkne nic." },
            new Section { Heading = "Stejný prvek v ruce", Clip = "rule_absorb", Body =
                "Trefí-li tě střela stejného prvku, jaký držíš v ruce, zmizí obě kouzla (ABSORBED): nic ti neudělá, jen máš prázdnou ruku. " +
                "Na tieru nezáleží.\n\nPlatí to jen pro přímý zásah - výbuch vedle, otřes ani plochu na zemi nezastaví. " +
                "Soupeř vidí, co držíš: ať hodí něco jiného." },
            new Section { Heading = "Vylákané přerušení", Clip = "rule_bait", Body =
                "Zahoď rozkreslenou runu pravým tlačítkem. Trefí-li tě do " + SpellTiers.BaitWindow + " s soupeřův vzduch (nebo země III), přišel naprázdno (BAITED) " +
                "a máš pevné ruce (STEADY HANDS): runu, kterou začneš do " + SpellTiers.SteadySeconds + " s, ti žádné kouzlo nepřeruší. Jednu. Odhodí tě to pořád.\n\n" +
                "Soupeř vidí zlatou záři kolem tvých rukou: ať počká." },
            new Section { Heading = "Plochy na zemi", Clip = "rule_patches", Body =
                "Oheň, led, blesk a vzduch (od tieru II) nechávají na zemi plochu. Zleva: pálí, klouže, nedá se v ní kreslit, vyhodí do vzduchu.\n\n" +
                "Každý smí mít najednou dvě - třetí vezme tu nejstarší. Působí na všechny, i na toho, kdo je udělal. Co udělají spolu, je v Kombinacích." },
            new Section { Heading = "Cooldown", Body =
                "Stejný prvek jde vytvořit znovu až " + SpellTiers.ElementCooldown + " s po minulém odeslání. " +
                "Runa prvku, který má ještě cooldown (nebo je zamčený), nevznikne - NOT READY - a čas kreslení je pryč. " +
                "Čára i rámeček v panelu jsou pak při kreslení červené. Runa dokreslená těsně před koncem (" + SpellTiers.QueueWindow + " s) ještě vznikne.\n" +
                "Navíc globální cooldown (GCD): po odeslání útočného kouzla nejde " + SpellTiers.GlobalCooldown + " s poslat žádné jiné útočné. " +
                "Bariéra má svůj vlastní - obrana nečeká na rytmus útoku. GCD tvoření nebrání: další runu nakresli a drž během " +
                "pauzy. Klik do " + SpellTiers.QueueWindow + " s před koncem se zapamatuje a kouzlo odletí samo. Panel kouzel dole ukazuje, co ještě čeká: tmavá ručička s odpočtem, samotné GCD bez čísla." },
            new Section { Heading = "Asistent míření", Body =
                "Střela, která by o kousek minula nepřítele, se k němu jemně stočí: jen když je od ní do " + Projectile.AssistRange + " m " +
                "a skoro přímo před ní, na volno (ne za zdí ani bariérou), nejvýš o " + Projectile.AssistPerMetre + "° na metr letu " +
                "a " + Projectile.AssistBudget + "° za celý let. Z 10 m to vyrovná zhruba půl metru vedle, zblízka skoro nic, ostrou zatáčku nikdy. " +
                "Jen pro hráče, boti míří sami." },
            new Section { Heading = "Zápas", Body =
                "Každý proti každému: kdo první dosáhne nastaveného počtu killů (výchozí " + MatchDirector.KillsToWin + "), vyhrává. " +
                "Týmy (Modří proti Červeným, max 3 na tým): počítají se killy celého týmu (výchozí 10). " +
                "Kouzla spoluhráčů ti nikdy neublíží ani tě neodhodí - střely tebou proletí. Jejich led ale klouže i tobě " +
                "a jejich updraft tě vyhodí vysoko jako je samotné. Jména spoluhráčů vidíš i přes zdi.\n" +
                "Po smrti jsi za 3 s zpátky na spawnu, který soupeř nevidí (v týmech na straně tvého týmu)." },
            new Section { Heading = "Lobby", Body =
                "Online hra začíná v lobby. Otevřenou hru (výchozí) kdokoli najde ve Find a game a připojí se jedním kliknutím; " +
                "soukromou jen ten, komu hostitel pošle kód. Hostitel vybírá mapu, režim a počet " +
                "killů a přidává boty; každý si vybere tým a dá Ready. Hostitel spustí zápas, až jsou všichni ready. " +
                "Když hostitel změní nastavení, ready se všem zruší. Po zápase se všichni vrátí do lobby." }
        };

        static GUIStyle cardHeading, badge, caption;
        static float openedAt = -1f;
        static float tabSlide = -1f;

        static void Styles()
        {
            if (heading != null) return;
            heading = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            body = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, richText = true };
            body.normal.textColor = new Color(0.9f, 0.9f, 0.93f);
            tabStyle = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            name = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, richText = true };
            small = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true, richText = true };
            small.normal.textColor = new Color(0.88f, 0.88f, 0.92f);
            close = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            cardHeading = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold };
            badge = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            caption = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        }

        /// <summary>
        /// Draws the help over everything, if it is open. Returns whether it is.
        ///
        /// In the menus' look (MenuArt): a pane of dark glass with a gold edge that eases in, tabs with a
        /// gold bar sliding under the chosen one, the rules in cards with gold headings. Cards light up at the
        /// edge under the mouse.
        /// </summary>
        public static bool Draw()
        {
            if (!Open) { openedAt = -1f; return false; }
            Styles();
            Event e = Event.current;
            bool repaint = e.type == EventType.Repaint;
            if (openedAt < 0f) { openedAt = Time.unscaledTime; WebWheel.Clear(); }
            float appear = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Time.unscaledTime - openedAt) / 0.22f));

            if (repaint)
            {
                // the room behind goes dark (linear blending: 0.85 reads as about two thirds)
                GUI.color = new Color(0.01f, 0.012f, 0.02f, 0.85f * appear);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }

            float w = Mathf.Min(1180f, Screen.width - 40f), h = Mathf.Min(980f, Screen.height - 40f);
            Rect panel = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f + (1f - appear) * 24f, w, h);
            if (repaint)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.6f * appear);
                GUI.DrawTexture(MenuArt.Grow(panel, 70f), MenuArt.Soft);
                GUI.color = Color.white;
                MenuArt.RoundRect(panel, new Color(0.045f, 0.05f, 0.072f, 0.96f * appear), 18f);
                MenuArt.RoundRect(panel, new Color(MenuArt.Gold.r, MenuArt.Gold.g, MenuArt.Gold.b, 0.28f * appear), 18f, 1.3f);
            }

            MenuArt.GlowText(new Rect(panel.x + 26f, panel.y + 14f, 400f, 44f), "Jak hrát", heading, MenuArt.Gold, 0.8f);
            if (MenuArt.Button(new Rect(panel.xMax - 126f, panel.y + 18f, 104f, 38f), "Zavřít", close)) Open = false;

            // the tabs, with a gold bar sliding under the chosen one
            float tw = Mathf.Min(150f, (w - 52f) / Tabs.Length - 8f), tx = panel.x + 26f, ty = panel.y + 70f;
            for (int i = 0; i < Tabs.Length; i++)
            {
                Rect r = new Rect(tx + i * (tw + 8f), ty, tw, 36f);
                bool over = r.Contains(e.mousePosition);
                float hv = MenuArt.Hover(MenuArt.Key("tab" + Tabs[i], r), over);
                if (repaint)
                {
                    if (hv > 0.01f) MenuArt.RoundRect(r, new Color(1f, 1f, 1f, 0.05f * hv), 8f);
                    tabStyle.normal.textColor = i == tab ? MenuArt.Gold : Color.Lerp(new Color(1f, 1f, 1f, 0.55f), Color.white, hv);
                    GUI.Label(r, Tabs[i], tabStyle);
                }
                if (GUI.Button(r, GUIContent.none, GUIStyle.none) && tab != i)
                {
                    tab = i;
                    ScrollTop();
                    MenuArt.Ripple(GUI.matrix.MultiplyPoint3x4(e.mousePosition), MenuArt.Gold);
                }
            }
            if (repaint)
            {
                if (tabSlide < 0f) tabSlide = tab;
                tabSlide = Mathf.Lerp(tabSlide, tab, Mathf.Clamp01(Time.unscaledDeltaTime * 14f));
                float bx = tx + tabSlide * (tw + 8f);
                MenuArt.RoundRect(new Rect(panel.x + 20f, ty + 40f, w - 40f, 1f), new Color(1f, 1f, 1f, 0.08f), 0f);
                MenuArt.Glow(new Vector2(bx + tw * 0.5f, ty + 40f), tw * 0.9f, new Color(MenuArt.Gold.r, MenuArt.Gold.g, MenuArt.Gold.b, 0.18f));
                MenuArt.RoundRect(new Rect(bx + 18f, ty + 38f, tw - 36f, 3f), MenuArt.Gold, 1.5f);
            }

            Rect view = new Rect(panel.x + 22f, panel.y + 124f, w - 44f, h - 140f);
            if (tab == 2) view.yMin += PickSpell(view);
            float contentWidth = view.width - 18f;

            ThinScrollbars(true);
            if (tab == 2) DrawSpell(view, contentWidth, Spells[spell]);
            else if (tab == 3) DrawCombinations(view, contentWidth);
            else DrawSections(view, contentWidth, tab == 0 ? Controls : Rules);
            ThinScrollbars(false);

            MenuArt.EndFrame();

            // Esc closes the help before it closes anything else
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { Open = false; escapedAt = Time.unscaledTime; e.Use(); }
            return true;
        }

        // ---------------------------------------------------------------- scrolling

        /// <summary>Where the wheel is taking the page; it glides there.</summary>
        static float goal;

        static void ScrollTop() { scroll = Vector2.zero; goal = 0f; }

        /// <summary>A scroll view whose wheel goes as far as the hand asked for and does not jump.</summary>
        static void BeginScroll(Rect view, float width, float total)
        {
            Event e = Event.current;
            float most = Mathf.Max(0f, total - view.height);
            if (e.type == EventType.ScrollWheel)
            {
                float pixels = WebWheel.Pixels(e);
                if (view.Contains(e.mousePosition)) goal += pixels;
                e.Use();
            }
            goal = Mathf.Clamp(goal, 0f, most);
            if (e.type == EventType.Repaint)
            {
                scroll.y = Mathf.Lerp(scroll.y, goal, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 20f));
                if (Mathf.Abs(scroll.y - goal) < 0.5f) scroll.y = goal;
            }
            float before = scroll.y;
            scroll = GUI.BeginScrollView(view, scroll, new Rect(0f, 0f, width, total));
            if (!Mathf.Approximately(scroll.y, before)) goal = scroll.y;   // the bar was dragged
        }

        // ---------------------------------------------------------------- a thin gold scrollbar

        static Texture2D track, thumb;
        static GUIStyle keepBar, keepThumb, keepUp, keepDown;

        /// <summary>Swaps the skin's scrollbar for a thin gold one while the help draws, and back after.</summary>
        static void ThinScrollbars(bool on)
        {
            if (on)
            {
                if (track == null) { track = Pill(new Color(1f, 1f, 1f, 0.06f)); thumb = Pill(new Color(0.95f, 0.78f, 0.42f, 0.75f)); }
                keepBar = GUI.skin.verticalScrollbar;
                keepThumb = GUI.skin.verticalScrollbarThumb;
                GUI.skin.verticalScrollbar = new GUIStyle(keepBar) { fixedWidth = 8f, border = new RectOffset(4, 4, 4, 4), margin = new RectOffset(6, 0, 0, 0), padding = new RectOffset(0, 0, 0, 0) };
                GUI.skin.verticalScrollbar.normal.background = track;
                GUI.skin.verticalScrollbarThumb = new GUIStyle(keepThumb) { fixedWidth = 8f, border = new RectOffset(4, 4, 4, 4) };
                GUI.skin.verticalScrollbarThumb.normal.background = thumb;
                keepUp = GUI.skin.verticalScrollbarUpButton;
                keepDown = GUI.skin.verticalScrollbarDownButton;
                GUI.skin.verticalScrollbarUpButton = new GUIStyle(GUIStyle.none) { name = keepUp.name, fixedWidth = 8f, fixedHeight = 0.01f };
                GUI.skin.verticalScrollbarDownButton = new GUIStyle(GUIStyle.none) { name = keepDown.name, fixedWidth = 8f, fixedHeight = 0.01f };
            }
            else if (keepBar != null)
            {
                GUI.skin.verticalScrollbar = keepBar;
                GUI.skin.verticalScrollbarThumb = keepThumb;
                GUI.skin.verticalScrollbarUpButton = keepUp;
                GUI.skin.verticalScrollbarDownButton = keepDown;
            }
        }

        static Texture2D Pill(Color c)
        {
            var t = new Texture2D(8, 16, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 8; x++)
                {
                    float cy = Mathf.Clamp(y + 0.5f, 4f, 12f);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(4f, cy));
                    t.SetPixel(x, y, new Color(c.r, c.g, c.b, c.a * Mathf.Clamp01(4f - d)));
                }
            t.Apply();
            return t;
        }

        // ---------------------------------------------------------------- cards

        const float Gap = 14f;

        /// <summary>A card a shade lighter than the pane, a touch more under the mouse.</summary>
        static Color CardFill(float hover)
        {
            return Color.Lerp(new Color(0.08f, 0.085f, 0.115f, 0.95f), new Color(0.1f, 0.105f, 0.14f, 0.95f), hover);
        }

        /// <summary>The plate of a card and its edge, brighter under the mouse.</summary>
        static void Plate(string key, Rect card, Color edge)
        {
            float hv = MenuArt.Hover(MenuArt.Key(key, card), card.Contains(Event.current.mousePosition));
            if (Event.current.type != EventType.Repaint) return;
            MenuArt.RoundRect(card, CardFill(hv), 12f);
            MenuArt.RoundRect(card, new Color(edge.r, edge.g, edge.b, 0.12f + 0.42f * hv), 12f, 1f + hv * 0.4f);
        }

        /// <summary>Whether any of it is in the window of the scroll view: only that is worth playing.</summary>
        static bool Seen(Rect view, Rect r) { return r.yMax > scroll.y && r.y < scroll.y + view.height; }

        // ---------------------------------------------------------------- the rules

        /// <summary>Beside the text where there is room, under it on a narrow screen.</summary>
        static bool Beside(float width) { return width >= 700f; }

        static float ClipWidth(float width) { return Beside(width) ? Mathf.Min(430f, width * 0.46f) : Mathf.Min(520f, width - 36f); }

        static float SectionHeight(Section sec, float width)
        {
            float inner = width - 36f, clip = ClipWidth(width), high = clip / HelpClips.Shape;
            if (sec.Clip != null && Beside(width))
                return Mathf.Max(42f + body.CalcHeight(new GUIContent(sec.Body), inner - clip - 18f) + 14f, high + 32f);
            float h = 42f + body.CalcHeight(new GUIContent(sec.Body), inner) + 14f;
            if (sec.Clip != null) h += high + 12f;
            if (sec.Picture != Drawn.Nothing) h += PictureHeight(inner) + 8f;
            return h;
        }

        static void DrawSections(Rect view, float width, Section[] sections)
        {
            float inner = width - 36f, total = 0f;
            foreach (Section sec in sections) total += SectionHeight(sec, width) + Gap;

            BeginScroll(view, width, total);
            float y = 0f;
            foreach (Section sec in sections)
            {
                float hgt = SectionHeight(sec, width);
                Rect card = new Rect(0f, y, width, hgt);
                y += hgt + Gap;
                if (!Seen(view, card)) continue;
                Plate("sec" + sec.Heading, card, MenuArt.Gold);
                if (Event.current.type == EventType.Repaint) MenuArt.RoundRect(new Rect(card.x, card.y + 14f, 3f, 22f), MenuArt.Gold, 1.5f);
                cardHeading.normal.textColor = MenuArt.Gold;
                GUI.Label(new Rect(18f, card.y + 12f, inner, 26f), sec.Heading, cardHeading);

                float textY = card.y + 42f, textW = inner;
                if (sec.Picture != Drawn.Nothing)
                {
                    Rect strip = new Rect(18f, textY + 2f, inner, PictureHeight(inner));
                    if (sec.Picture == Drawn.Runes) AllRunes(strip); else Tiers(strip);
                    textY = strip.yMax + 8f;
                }
                float clip = ClipWidth(width), high = clip / HelpClips.Shape;
                if (sec.Clip != null && Beside(width))
                {
                    HelpClips.Draw(new Rect(width - 16f - clip, card.y + 16f, clip, high), sec.Clip, MenuArt.Gold);
                    textW = inner - clip - 18f;
                }
                float bh = body.CalcHeight(new GUIContent(sec.Body), textW);
                GUI.Label(new Rect(18f, textY, textW, bh), sec.Body, body);
                if (sec.Clip != null && !Beside(width))
                {
                    Rect under = new Rect(18f, textY + bh + 12f, clip, high);
                    if (Seen(view, under)) HelpClips.Draw(under, sec.Clip, MenuArt.Gold);
                }
            }
            GUI.EndScrollView();
        }

        // ---------------------------------------------------------------- runes that draw themselves

        static float PictureHeight(float inner) { return Mathf.Clamp(inner / 6f - 10f, 60f, 118f) + 24f; }

        /// <summary>All six in a row, one after another, each with its spell's name.</summary>
        static void AllRunes(Rect strip)
        {
            float cell = strip.width / Spells.Length, size = Mathf.Min(cell - 10f, strip.height - 24f);
            for (int i = 0; i < Spells.Length; i++)
            {
                SpellInfo s = Spells[i];
                Rect box = new Rect(strip.x + cell * (i + 0.5f) - size * 0.5f, strip.y, size, size);
                HelpRunes.Draw(box, s.Rune, s.Colour, 1.1f, 2.2f, i * 0.28f);
                caption.normal.textColor = s.Colour;
                GUI.Label(new Rect(strip.x + cell * i, box.yMax + 2f, cell, 20f), s.Name, caption);
            }
        }

        /// <summary>The same rune drawn badly, well and exactly.</summary>
        static void Tiers(Rect strip)
        {
            string[] says = { "", "I - roztřeseně", "II - slušně", "III - přesně" };
            Color[] tint = { Color.white, new Color(0.62f, 0.62f, 0.66f), new Color(0.72f, 0.84f, 1f), MenuArt.Gold };
            float cell = Mathf.Min(200f, strip.width / 3f), size = strip.height - 24f, x = strip.x + (strip.width - cell * 3f) * 0.5f;
            for (int t = 1; t <= 3; t++)
            {
                int tier = t;
                Rect box = new Rect(x + cell * (t - 0.5f) - size * 0.5f, strip.y, size, size);
                HelpRunes.Draw(box, "tier" + t, () => TierStroke(tier), tint[t], 1.3f, 2.2f, (t - 1) * 0.3f);
                caption.normal.textColor = tint[t];
                GUI.Label(new Rect(x + cell * (t - 1), box.yMax + 2f, cell, 20f), says[t], caption);
            }
        }

        /// <summary>How far the hand shakes for each tier. Read by the game's own eye these come out with precision 0.39,
        /// 0.80 and 0.99: tiers I, II and III (Tools > Arena > Check the Help).</summary>
        static readonly float[] Shake = { 0f, 0.09f, 0.04f, 0f };

        /// <summary>A stroke worth exactly this tier.</summary>
        public static List<Vector2> TierStroke(int tier)
        {
            Vector2[] c = GestureTemplates.Corners(GestureTemplates.Sowulo);
            var points = new List<Vector2>();
            float walked = 0f;
            for (int i = 1; i < c.Length; i++)
            {
                Vector2 along = (c[i] - c[i - 1]).normalized, across = new Vector2(-along.y, along.x);
                float len = Vector2.Distance(c[i - 1], c[i]);
                int n = Mathf.CeilToInt(len / 0.03f);
                for (int k = 0; k < n; k++)
                {
                    walked += len / n;
                    points.Add(Vector2.Lerp(c[i - 1], c[i], k / (float)n) + across * Mathf.Sin(walked * 7f) * Shake[tier] * 2f);
                }
            }
            points.Add(c[c.Length - 1]);
            return points;
        }

        // ---------------------------------------------------------------- the spells

        /// <summary>The six runes to choose from, over the page of the chosen one. Returns how much room they took.</summary>
        static float PickSpell(Rect view)
        {
            const float High = 58f;
            Event e = Event.current;
            float cell = (view.width - 18f - 8f * (Spells.Length - 1)) / Spells.Length;
            bool named = cell >= 118f;
            for (int i = 0; i < Spells.Length; i++)
            {
                SpellInfo s = Spells[i];
                Rect r = new Rect(view.x + i * (cell + 8f), view.y, cell, High);
                bool on = i == spell;
                float hv = MenuArt.Hover(MenuArt.Key("pick" + s.Name, r), r.Contains(e.mousePosition));
                Color c = s.Colour;
                if (e.type == EventType.Repaint)
                {
                    if (on) MenuArt.Glow(r.center, cell * 1.2f, new Color(c.r, c.g, c.b, 0.16f));
                    MenuArt.RoundRect(r, on ? new Color(c.r * 0.2f, c.g * 0.2f, c.b * 0.2f, 0.95f) : CardFill(hv), 12f);
                    MenuArt.RoundRect(r, new Color(c.r, c.g, c.b, on ? 0.85f : 0.16f + 0.5f * hv), 12f, on ? 1.8f : 1f);
                    float icon = 34f, ix = named ? r.x + 12f : r.center.x - icon * 0.5f;
                    Texture2D rune = RuneIcons.Get(s.Rune, c, 64);
                    GUI.color = new Color(1f, 1f, 1f, on ? 1f : 0.7f + 0.3f * hv);
                    if (rune != null) GUI.DrawTexture(new Rect(ix, r.y + (High - icon) * 0.5f, icon, icon), rune);
                    GUI.color = Color.white;
                    if (named)
                    {
                        caption.normal.textColor = on ? c : new Color(c.r, c.g, c.b, 0.75f);
                        GUI.Label(new Rect(ix + icon, r.y, r.xMax - ix - icon - 4f, High), s.Name, caption);
                    }
                }
                if (GUI.Button(r, GUIContent.none, GUIStyle.none) && !on)
                {
                    spell = i;
                    ScrollTop();
                    MenuArt.Ripple(GUI.matrix.MultiplyPoint3x4(e.mousePosition), c);
                }
            }
            return High + 14f;
        }

        /// <summary>One spell: its rune drawing itself, what it is, and every tier and form of it at work.</summary>
        static void DrawSpell(Rect view, float width, SpellInfo s)
        {
            float plate = width >= 560f && view.height >= 520f ? 128f : 96f, textX = plate + 40f, textW = width - textX - 18f;
            float basics = body.CalcHeight(new GUIContent(s.Basics), textW);
            float top = Mathf.Max(plate + 32f, 16f + 34f + 24f + basics + 44f);
            float total = top + Gap + GridHeight(s.Cards, width);

            BeginScroll(view, width, total);
            Color c = s.Colour;
            Rect card = new Rect(0f, 0f, width, top);
            Plate("spell" + s.Name, card, c);
            Rect box = new Rect(16f, 16f, plate, plate);
            if (Event.current.type == EventType.Repaint)
            {
                MenuArt.Glow(box.center, plate * 1.5f, new Color(c.r, c.g, c.b, 0.13f));
                MenuArt.RoundRect(box, new Color(0.03f, 0.035f, 0.05f, 0.92f), 14f);
                MenuArt.RoundRect(box, new Color(c.r, c.g, c.b, 0.5f), 14f, 1.4f);
            }
            HelpRunes.Draw(MenuArt.Grow(box, -8f), s.Rune, c);
            name.normal.textColor = c;
            GUI.Label(new Rect(textX, 14f, textW, 34f), s.Name, name);
            small.normal.textColor = new Color(0.67f, 0.67f, 0.72f);
            GUI.Label(new Rect(textX, 48f, textW, 24f), s.Czech, small);
            GUI.Label(new Rect(textX, 82f + basics, textW, 24f), "Jedním tahem, z kteréhokoli konce.", small);
            small.normal.textColor = new Color(0.88f, 0.88f, 0.92f);
            GUI.Label(new Rect(textX, 74f, textW, basics), s.Basics, body);

            Grid(view, s.Cards, top + Gap, width, c);
            GUI.EndScrollView();
        }

        static void DrawCombinations(Rect view, float width)
        {
            const string Lead = "Kouzla na sebe působí. Na změnu plochy nebo stěny potřebuješ tier II a výš; blesk do vody a ledu a všechno s mokrým funguje i na tieru I. Plochu na zemi může udělat kdokoli, i soupeř.";
            float lead = body.CalcHeight(new GUIContent(Lead), width - 8f) + 12f;
            BeginScroll(view, width, lead + GridHeight(Combinations, width));
            GUI.Label(new Rect(4f, 0f, width - 8f, lead), Lead, body);
            Grid(view, Combinations, lead, width, MenuArt.Gold);
            GUI.EndScrollView();
        }

        // ---------------------------------------------------------------- clips in a grid

        static int Columns(float width) { return width >= 620f ? 2 : 1; }
        static float CardWidth(float width) { int n = Columns(width); return (width - Gap * (n - 1)) / n; }

        static float CardHeight(Card k, float w)
        {
            float text = small.CalcHeight(new GUIContent(k.Text), w - 28f);
            return 10f + (k.Title != null ? 40f : 0f) + (w - 20f) / HelpClips.Shape + 10f + text + 14f;
        }

        static float RowHeight(Card[] cards, int from, int columns, float w)
        {
            float h = 0f;
            for (int i = from; i < Mathf.Min(cards.Length, from + columns); i++) h = Mathf.Max(h, CardHeight(cards[i], w));
            return h;
        }

        static float GridHeight(Card[] cards, float width)
        {
            float h = 0f;
            int n = Columns(width);
            for (int i = 0; i < cards.Length; i += n) h += RowHeight(cards, i, n, CardWidth(width)) + Gap;
            return h;
        }

        static void Grid(Rect view, Card[] cards, float y, float width, Color colour)
        {
            int n = Columns(width);
            float w = CardWidth(width);
            for (int row = 0; row < cards.Length; row += n)
            {
                float h = RowHeight(cards, row, n, w);
                for (int i = row; i < Mathf.Min(cards.Length, row + n); i++)
                {
                    Rect r = new Rect((i - row) * (w + Gap), y, w, h);
                    if (Seen(view, r)) DrawCard(view, cards[i], r, colour);
                }
                y += h + Gap;
            }
        }

        static void DrawCard(Rect view, Card k, Rect r, Color colour)
        {
            Plate("card" + k.Clip + k.Title, r, colour);
            float y = r.y + 10f;
            if (k.Title != null)
            {
                float x = r.x + 12f;
                if (Event.current.type == EventType.Repaint)
                {
                    x = Icon(k.First, k.FirstColour, x, y);
                    if (k.First != null && k.Second != null) { caption.normal.textColor = new Color(1f, 1f, 1f, 0.6f); GUI.Label(new Rect(x - 2f, y, 16f, 30f), "+", caption); x += 14f; }
                    x = Icon(k.Second, k.SecondColour, x, y);
                    cardHeading.normal.textColor = MenuArt.Gold;
                    GUI.Label(new Rect(x + 6f, y + 2f, r.xMax - x - 12f, 26f), k.Title, cardHeading);
                }
                y += 40f;
            }
            Rect clip = new Rect(r.x + 10f, y, r.width - 20f, (r.width - 20f) / HelpClips.Shape);
            if (Seen(view, clip)) HelpClips.Draw(clip, k.Clip, colour);
            if (k.Badge != null && Event.current.type == EventType.Repaint)
            {
                // over the corner of the picture: which tier, or which form of the spell, this is
                badge.normal.textColor = colour;
                Rect b = new Rect(clip.xMax - badge.CalcSize(new GUIContent(k.Badge)).x - 34f, clip.yMax - 34f, badge.CalcSize(new GUIContent(k.Badge)).x + 24f, 24f);
                MenuArt.RoundRect(b, new Color(0.03f, 0.035f, 0.05f, 0.9f), 12f);
                MenuArt.RoundRect(b, new Color(colour.r, colour.g, colour.b, 0.75f), 12f, 1.2f);
                GUI.Label(b, k.Badge, badge);
            }
            GUI.Label(new Rect(r.x + 14f, clip.yMax + 10f, r.width - 28f, r.yMax - clip.yMax - 10f), k.Text, small);
        }

        static float Icon(string rune, Color c, float x, float y)
        {
            if (rune == null) return x;
            Texture2D icon = RuneIcons.Get(rune, c, 64);
            if (icon != null) GUI.DrawTexture(new Rect(x, y + 1f, 28f, 28f), icon);
            return x + 32f;
        }
    }
}
