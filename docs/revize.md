# Revize hry, 23. 12. 2026

Celá hra od A do Z: fyzika kouzel, pohyb, hitboxy a síť, textury a výkon, balanc, zábava. Čísla jsou nově
změřená, ne opsaná z MECHANIKA.md. Měřidla zůstala v projektu (`Tools/Arena/…`) a jdou pustit znovu.
Stav před odpověďmi na otázky; co se podle nich změnilo, je v části Rozhodnuto.

**Nejdůležitější tři věci**

1. Z mapy šlo vyskočit a padat donekonečna, na Ruins rovnou ze země. Opraveno.
2. Připojený hráč vidí soupeře o 0,14 s pozadu, takže přesně mířená střela na běžícího většinou mine. Polovinu
   z toho dělá jedno nastavení. Návrh 5.
3. Skutečné tahy myší jsou tak malé, že **89 % kouzel má jen 0,7× velikost**, kterou uvádí dokument. Boti mají
   1,0×. Rozhodnuto: velikost tahu už nerozhoduje o ničem.

## Co je prověřené

| Oblast | Čím a kolikrát | Našlo se | Neprověřené a proč |
|---|---|---|---|
| **1. Fyzika kouzel** | `Audit Spells`: 263 kontrol proti tabulkám a ~140 čísel navíc; 5 kouzel × 3 tiery proti člověku, zdi, zemi, bariéře, kopuli, ledové stěně, víru a všem 8 plochám; 4 snímkové frekvence | 8 chyb, opravené. Po opravách 263 v pořádku, 0 chyb. Poškození, rychlosti, kombinace a odrazy sedí | Vzhled efektů (posuzuješ ty) |
| **2. Pohyb** | `Audit Movement`; `Audit Walking`: 40 běhů po 12 s na 5 mapách (2 420 m, po opravách; před nimi 54 běhů), 376 skoků u krajů map, 20 startů z plošin | 4 chyby, opravené. Propadnutí do podlahy 0. Zaseknutí 2 (Sanctum, Crossing): v obou měřidlo řezalo roh bloku, člověk ho obejde | Kamera na schodech poskočí o 0,3–0,4 m za snímek (viz otázka 6) |
| **3. Hitboxy a síť** | `Audit Hitboxes`: 10 500 střel v 7 pózách proti skutečné kůži postavy; `LagAudit`: 72 střel přes Relay na běžící cíl | Hitboxy v pořádku. Síť: předstih navíc 0,10–0,20 s | Skutečný web jako host: měřil jsem host v editoru proti serveru v jiném procesu, přes stejný Relay a stejný kód. Mobilní síť s výpadky |
| **4. Textury a výkon** | `Audit Look` na 5 mapách, výpis webového buildu, `Audit Overlaps`, doba snímku ve webu (trénink a 5 botů) | Dům na Ruins 41 px/m, 11,4 MB ukázkových souborů ve webu; únik materiálů a záseky při prvním kouzlu (oboje opravené) | Slabý počítač a telefon (nemám) |
| **5. Balanc** | `BotBench`: 6 botů, Crossing a Ruins, na každé 3 × 3 minuty; 5 soubojů dvou botů; vír, skok a beran skriptem | Oheň dává o 40 % víc na jedno seslání, led + blesk 86 ze 100, země se špatně kreslí | Lidé. Boti míří jinak než ty a vír ani skok nepoužívají |
| **6. Zábava** | Čas v boji, čas do první rány, tempo smrtí z běhů výše; záznam tvých 540 skutečných tahů (`CastLog.csv`, září) | Ve dvou je hra 60–85 % času prázdná; zásah nemá žádné potvrzení | Názor, dokud to nezahraješ s lidmi |

### Co je v pořádku

- **Hitboxy sedí na postavě mage2.** Z 1 472 střel vedených skrz viditelné tělo neminula žádná. Okrajem se tělo
  otřelo a minulo 47 z 4 156 (1,1 %, podle pózy do 4 %). Zásah „vzduchem“ (víc než 10 cm od kůže) ani jednou.
- **Žádné kouzlo se neliší od tabulky** v poškození, rychlosti, velikosti ani trvání plochy, opotřebení bariéry,
  síle odrazu, úhlu víru nebo výsledku kombinace. Z 120 kombinací kouzla a plochy se všechny popsané chovají, jak mají.
- **Mapy:** krytí PASS na všech pěti (nejhůř 4,4 / 4,7 / 4,8 / 7,4 / 6,4 m), prosvítání ploch 0, dosažitelnost 97,7–100 %.
- **Kouzla jsou čitelná proti pozadí** na všech mapách; nejhůř na Valley (viz níž).
- **Pohyb** odpovídá dokumentu: rozjezd 0,32 s, zastavení 0,24 s, otočka úhybu 0,46 s.

## Opravené chyby

Každá v samostatném commitu, čísla před → po. Všechny ve větvi `revize`.

| Commit | Co | Před | Po |
|---|---|---|---|
| `9fa42a8` | **Skokem se vzduchem šlo ven z mapy** a padat donekonečna | Ruins 30 z 58 pokusů, Sanctum 8 ze 114, Temple 5 ze 74, Crossing 1 z 68 | 0 z 376 na všech mapách; kdo se pod svět dostane jinak, za 1,75 s padne a vrátí se na spawn |
| `194bc45` | Z rampy a schodů se běželo vzduchem (bez zatáčení a brzdění) | 66 / 91 / 95 % cesty na 20 / 30 / 38°; mapy 60–89 % | 0 % na rampách; Temple, Crossing a Valley 0 % (jen 11–18 snímků), Ruins 5 %. Sanctum 60 % (z 89): tam jsou to pády ze skutečných hran 0,45 m, ne rampy |
| `51a8297` | Hlava se držela stropu | 0,53–0,68 s | 0,10–0,12 s |
| `6a44264` | Skok byl nižší, čím pomalejší počítač | 1,29 m při 60, 1,16 m při 20 sn./s | 1,35 m vždy |
| `4f574bd` | Výbuch ohně III šel skrz zeď, bariéru i kopuli | 15,5 za zdí, 14,2 v kopuli | 0 |
| `67c1ff0` | Hořící plocha pálila skrz zeď | 24,7 za 5 s | 0 |
| `b24ea00` | Vzduch do zdi zranil toho, kdo stál za ní | 12 (náraz) | 0 |
| `c8cd939` | Bariéra vyrostla na hlavě nepřítele nebo na mostě nad tebou | 1,89 a 2,80 m nad zemí | 0 |
| `7870310` | Hoření nevyplatilo poslední díl, plocha závisela na snímcích | 7,9 z 9,0; plocha 21,4 z 22,5 při 30 sn./s | 9,0; 22,5 vždy |
| `70f7707` | Kámen dopadal před kruh na zemi | o 0,2 m (60 sn./s) až 0,6 m (20 sn./s) | 0,0 m |
| `9f4e23b` | Kouzla nechávala v paměti materiály | 129 → 345 za 1,5 min | 239 → 245 za 3 min |
| `253c783` | Ve webu se hra zasekla při prvním seslání každého kouzla (prohlížeč teprve překládal shader) | 38–82 ms na kouzlo, v boji s 5 boty až 287 ms | trénink 0 záseků nad 33 ms, boj nejhůř 66 ms; načtení mapy je o 0,5–1,2 s delší |
| `adfc683` | Tréninkový kruh výbuchu ohně III měl vždy 2,5 m | výbuch je 1,75–3,5 m podle runy | kruh = výbuch |

`e0fe552` opravuje MECHANIKA.md tam, kde si odporovala nebo číslo neplatilo (výdrž bariéry 44/39/8 → 26/24/7, blesk
do země, „nedotknutelné“ držené kouzlo, úspěšnost runy země).

## Nálezy, které jsem jen zapsal

| Nález | Kde | Jak ho vyvolat | Číslo | Co to udělá hráči |
|---|---|---|---|---|
| Cíl je vidět pozadu | `Net/OwnerNetworkTransform.cs:13` | `LagAudit`, host a připojený přes Relay | 134–142 ms, 0,7–1,0 m | Přesně mířená střela na běžícího mine |
| Kouzla jsou menší než v dokumentu | `Gestures/GestureCaster.cs:190` | Nakreslit runu běžným tahem, medián 105 px | 0,7× u 89 % run | Užší plochy i bariéra než mají boti |
| Runa země nevychází | `Gestures/GestureTemplates.cs:75` | `Rune Recognition Bench` | 71 % průměrná, 42 % odfláknutá ruka | Sáhne po jiném prvku |
| Led + blesk | `Gestures/Projectile.cs:922` | Led II na zem pod cíl, blesk II do cíle | 85,8 ze 100 | Dvě kouzla a je po něm, bez šance uhnout |
| Magma dá víc než zásah | `Gestures/SpellTiers.cs:221` | Oheň II na zem, země II na něj, stát 7 s | 50,4 (nejsilnější přímý zásah 38,9) | Porušuje pravidlo o plochách |
| Kamera poskočí na schodech | `Player/ThirdPersonCamera.cs:133` | `Audit Walking`, běh po schodech | 0,31–0,40 m za snímek | Obraz cukne při míření |
| Dům na Ruins je rozmazaný | `Materials/Ruins/Ruins_House.mat` | `Audit Look` na Ruins | 41 px/m, terasy 56 | Vedle ostré dlažby (341) bije do očí |
| Ukázky balíků ve webu | `Assets/Vefects/*/Demo/Resources` | Výpis webového buildu | 11,4 MB před kompresí | Delší načítání |
| Cíle botů uvnitř bloků | `Net/BotNav.cs:67` | 400 náhodných cílů na Crossing | 20 ze 400 | Bot chvíli tlačí do zdi |
| Server nic neověřuje | `Net/PlayerNet.cs:323` | Přečteno v kódu, nezkoušeno | – | Upravený klient může střílet bez cooldownu |

**Síť.** Cíl je vidět o 134–142 ms pozadu při pingu 73 ms: 0,7 m u běžícího, 1,0 m
u sprintujícího. Kdo míří přesně podle letu, trefí běžícího bleskem 1 ze 4 a ohněm 2 ze 4; 4 ze 4 až s předstihem
navíc 0,10–0,20 s. Hostitel tuhle nevýhodu nemá. Asi 70 ms dělá vyhlazování knihovny.

**Velikost kouzel.** `sizeReferencePixels = 250`. Medián tvých skutečných run je 105 px, takže
velikost sedí na dně 0,7×: hořící plocha 1,75 m místo 2,5, led 2,1 místo 3, otřes 1,4 místo 2, bariéra 1,96 místo 2,8 m.
Boti kreslí na 1,0×. (90 povedených run, září, jeden člověk.)

**Balanc** (18 minut, 6 botů na 60 %; v závorce s hořením):

| prvek | podíl poškození | sesláno | zásahů | na jedno seslání | killy |
|---|---|---|---|---|---|
| oheň | 31 % (42 %) | 392 | 35 % | **11,0** | 22 + 7 hořením |
| led | 25 % | 325 | 28 % | 7,7 | 28 |
| země | 14 % | 182 | 14 % přímo + otřes | 7,7 | 18 |
| blesk | 15 % | 236 | 30 % | 6,2 | 12 |
| vzduch | 4 % (nárazy) | 244 | 52 % | 0 | 4 |

- 5,2 smrti za minutu, od první rány do smrti v průměru 35 s. Na papíře (všechno trefí) 4 kouzla, 4,5 s.
- **Skoro bez protihry: led na zem + blesk.** 85,8 ze 100 životů za dvě seslání, od čistého blesku není kdy uskočit. Na
  druhém místě magma: 50 za 7 s, víc než jakýkoli přímý zásah, proti vlastnímu pravidlu „plocha nikdy nedá víc než zásah“.
- **Nevyplatí se:** blesk mimo led (nejméně na seslání) a země pro člověka, protože se nedaří nakreslit: průměrné
  ruce vyjde v 71 %, odfláknuté ve 42 % (ostatní runy 96–100 % a 79–94 %).
- Zblízka: kdo couvá před sprintujícím ze 4 m, má ho u sebe za 1,4 s, a když kreslí, za 0,7 s. Nejrychlejší runa trvá
  tobě 0,7 s (medián), vzduch 1,0 s.

**Zábava.** Šest botů je v boji 50 % času a první rána po oživení padne za 3,9 s. Dva boti jsou v boji jen 15–39 %
času, první rána za 14–21 s, na Ruins a Sanctu nepadl za 110 s nikdo. Online se ale zatím bude hrát hlavně ve dvou.
Hráč, který trefí, dostane jen číslo: žádný zvuk ani značku na zaměřovači.

**Textury a výkon.**
- Dům na Ruins má 41 pixelů na metr, terasy 56, most 112; zdi 128, dlažba 341, obrazovka 1080p jich z 5 m ukáže asi 190 (výpočet). Rozložení
  textury domu používá jen 20 % její plochy.
- Snímek ve webu na Ruins: medián 4,4 ms v tréninku, 7,7 ms s 5 boty (95 % pod 9,5 ms). Je to práce procesoru, ne grafické
  karty. Stahuje se 58,5 MB.
- Ve webu je 11,4 MB (před kompresí) ukázkových souborů z balíků efektů. Jsou ve složkách `Demo/Resources` a Unity
  takové složky přibaluje vždy.
- Postava mage2 má 50 tisíc trojúhelníků a nosí ji každý. Celý dům má 8,6 tisíce.
- Na Valley vystupují led, blesk, vzduch a země proti pozadí nejmíň (průměr 17–19 bodů, jinde 21–62; pod 10 je špatně vidět).
- `Test Gesture Recognizer` hlásí 0 z 50: zkouší čáry, které hra už nemá. Je mrtvý, ostatní testy run ho nahradily.

## Návrhy

Nejdřív tři známé problémy, pak zbytek; v každé skupině podle poměru zábavy k práci.

**1. Vzdušná plocha jen vyhazuje, střely stáčí jen vír.** *(malá práce)*
Hráč: plocha je výtah a past, vír je štít proti střelám; dnes dělají totéž. Protihra: přes plochu se dá střílet, vír
obejde blesk a kámen. Riziko: plocha zeslábne, kdo se za ni schovával, přijde o clonu. Poznáme podle: střely nad plochou
odkloněné 0 (dnes všechny), a jestli lidé víří i pokládají.

**2. Úkrok, který nezruší kreslení.** *(střední)*
Hráč: poklepne směr, skočí o 3 m za čtvrt vteřiny a kreslí dál; stojí půl staminy a rozkreslená runa klesne o tier. Zblízka
má konečně kam a co. Protihra: blesk, led na zemi (úkrok po něm ujede), dva úkroky a dost. Riziko: přestane se trefovat.
Poznáme podle: útěk z 4 m na 8 m do 3 s dnes 0 %, cíl kolem 40 %; zásahy botů nesmí spadnout z 28–35 % pod 25 %.

**3. Ohnisko: jedno místo, o které se hraje.** *(větší)*
Hráč: každých 40 s se na jednom ze tří míst mapy rozsvítí kámen; kdo u něj stojí 4 s sám, má bod jako za zabití. Protihra:
je vidět 5 s předem, vyfoukneš ho, zaledníš, zavřeš ohradou; nepřítel uvnitř odpočet zastaví. Riziko: kempení v kopuli.
Poznáme podle: čas v boji ve dvou z 15–39 % nad 50 %, první rána po oživení pod 10 s.

**4. Potvrzení zásahu.** *(malá)*
Hráč: křížek na zaměřovači a krátký zvuk, jiný pro zabití. Ví hned, že trefil, i na dálku a za kouřem. Protihra není potřeba,
číslo ukazuje totéž. Riziko: hluk, proto jen přímé zásahy, ne hoření. Poznáme podle: podíl dalších střel na zraněný cíl do 3 s.

**5. Vidět soupeře tam, kde je.** *(malá)*
Vyhlazování ze 100 na 33 ms: cíl pozadu 68 místo 137 ms, pohyb pořád plynulý (kolísání 0,09 místo 0,05 m/s). Hráč připojený
přes síť přestane míjet běžící. Protihra se nemění. Riziko: na špatném Wi-Fi pohyb trochu cuká. Poznáme podle: potřebný
předstih z 0,15 na 0,07 s (`LagAudit`).

**6. Led + blesk se před výbojem na chvíli rozsvítí.** *(malá)*
Hráč: 0,4 s plocha září a praská, kdo vyskočí, uteče. Stejné pravidlo jako u vzduchové bomby. Protihra: skok (kdo je ve vzduchu,
výboj ho mine už dnes). Riziko: kombo zeslábne moc; poškození bych proto neměnil. Poznáme podle: 86 ze 100 dostane jen část
zasažených, blesk si udrží aspoň 10 % killů.

**7. Zásah trhne rukou.** *(malá, už rozhodnuté)*
Hráč: pod palbou kreslí hůř, v krytu líp; kryty dostanou smysl. Protihra: schovat se, úkrok. Riziko: kdo trefí první, vyhraje;
proto nejvýš o tier. Poznáme podle: tier run kreslených do 1 s po zásahu, a že od rány do smrti neklesne pod 20 s.

**8. Duel na kola.** *(střední)*
Hráč: dva lidé, na tři vyhraná, životy se mezi koly doplní, kolo má strop 90 s. Napětí místo běhání. Protihra je celý smysl.
Riziko: čekání dalších v místnosti. Poznáme podle: délka kola pod 60 s, čas v boji nad 50 %.

**9. Lehčí start a ostřejší Ruins.** *(střední)*
Vyhodit ukázky z balíků, ubrat mage2 na ~15 tisíc trojúhelníků, přeskládat texturu domu. Hráč: hra naběhne dřív a dům nebude
rozmazaný. Riziko: zjednodušená postava u ramen a pláště, posoudíš ty. Poznáme podle: stahování z 58,5 MB pod 50 MB, dům
nad 100 px/m, snímek s 5 boty pod 7,7 ms.

**10. Boti umí vír, skok a šplhání.** *(střední)*
Hráč: trénink a prázdné lobby hrají hru, která existuje. Protihra: stejná jako proti lidem. Riziko: boti budou otravní na nízké
dovednosti, proto až od 40 %. Poznáme podle: podíl víru a skoku v jejich kouzlech, kolik ze 156 míst na Ruins, kam se dá jen šplhat, dosáhnou (dnes 0).

## Rozhodnuto (David, 23. 12.)

| Otázka | Rozhodnutí | Před | Po |
|---|---|---|---|
| 1. Velikost kouzel podle tahu `17037c0` | Nechce ji vůbec: **gesto určuje jen kouzlo a tier** | plocha ohně II 1,75–3,50 m, stěna II 2,65–5,29 m, vzduch II 13,2–14,4 m/s | 2,50 m, 3,78 m, 13,8 m/s, vždy |
| 2. Runa země `a3a6255` | Delší trn | průměrná ruka 71 %, odfláknutá 42 % | 97 %, 72 % |
| 3. Oheň na zemi a bariéra `9157756` | Zastaví ho (hořící plocha, magma, ohnivá čára) | 24,7 za 5 s za stěnou, 9,0 za 2 s v kopuli | 0 a 0 |
| 4. Otřes přes ledovou stěnu `ce5f3ac` | Stěna jednou ochrání | 9,5 poškození, 0,12 m | 0 a 0 |
| 5. Magma | Neubírat; je to zapsaná výjimka | 50 za 7 s | 50 za 7 s |
| 6. Kamera na schodech `04cd067` | Vyhladit | 0,10–0,19 m za snímek, na mapách až 0,40 | 0,06–0,08 m |
| 7. Vlastní vzdušná plocha | Vyhazuje dál na 4 m | – | beze změny |

Návrhy 1–10 schválené nejsou a nic z nich v kódu není.

K otázce 1 patřila ještě jedna věc, kterou ukázal až test ve webu: velká runa narazila na okraj obrazovky, zploštila se
a ztratila tier. Runa vysoká 400 px na 1280×720 měla tier III ve 22 % místo 49 % a 4 % se nepoznala, 600 px se nepoznalo
19 %. Teď se čte celý tah a na okraji se zastaví jen jeho čára; velikost pak výsledek nemění (`2f73b3e`).

Kouzla nakreslená běžným tahem jsou teď o 43 % větší než dřív (89 % jich mělo 0,7×) a stejná jako u botů. Poškození,
ze kterého vycházejí tabulky, se nezměnilo: tier má pevné číslo, které dřív dával střed jeho rozsahu.

## Závěrečné kontroly

Po změnách z části Rozhodnuto:

- `Audit Spells`: 283 ok, 0 chyb. Přibyla velikost a přesnost gesta, schody a oheň pod bariérou i kopulí.
  `Audit Hitboxes`: 0 z 1 472. `Audit Movement`: beze změny. `Test Rune Set`: všech 6 run drží.
- `Audit Walking` (Ruins, Crossing, Valley, 12 běhů, 711 m, 212 skoků u krajů): propadnutí 0. Zaseknutí 1, na výstupku
  pod mostem na Ruins; měřidlo tam tlačilo do pilíře a směrem od něj se odejde normálně.
- Skákání do schodů ve sprintu hne obrazem až o 0,14 m za snímek; to je skok sám (tělo 0,13 m), nevyhlazuje se.
- Konzole Unity po všech auditech: 0 chyb.
- Webový build 23. 12. 12:21 (na webu od 12:28, server ve stejné verzi): trénink na Ruins, všech 6 run malých (55 px)
  i velkých (230 px) dalo tier III a stejné kouzlo; Find a game; soukromá místnost s 2 boty a druhým připojeným hráčem,
  oba sesílali bez chyby v konzoli.

Před nimi:

- `Audit Spells`: 263 ok, 0 chyb (před opravami 227 ok, 37 chyb). `Audit Hitboxes`: 0 z 1 472.
- `Audit Movement`, `Audit Walking` (5 map), audity krytí Temple / Crossing / Valley / Ruins / Layout: v pořádku.
- `Audit Overlaps`: 0 na všech mapách. `Test Rune Set`: všech 6 run drží.
- Konzole Unity po všech auditech: 0 chyb.
- Lokální webový build 23. 12. 11:34 v prohlížeči: trénink na Ruins (všech 6 run nakresleno a sesláno), Find a game a soukromá
  místnost s 5 boty bez chyby v konzoli hry; dialog `getDynCaller` se už neobjevil. Panel prohlížeče neumí zamknout myš
  (`WrongDocumentError`), zámek jsem proto v testu napodobil; v běžném Chromu se to netýká.
- `Audit Walking` běžel po opravách pohybu, ale před posledními dvěma opravami (materiály, zahřátí efektů); těch se pohyb netýká.
