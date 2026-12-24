# Mage Cast — o čem ta hra je

Stav k 23. 12. 2026 (revize celé hry, viz `docs/revize.md`).

Dokument je úvod do hry, ne specifikace. Je rozdělený na tři části, protože se snadno slijí do jedné:
**co je postavené**, **co je rozhodnuté ale nepostavené** a **co je otevřené**. Čísla nejsou odhady —
pocházejí z nástrojů v `Assets/Editor/`, které jdou pustit znovu.

---

## Jedna věta

Multiplayerová PvP aréna ze třetí osoby, kde se kouzla neseslávají klávesou, ale **nakreslí myší**.

---

## Pravidlo, ze kterého plyne všechno ostatní

**Kreslení tě dělá zranitelným.**

Když kreslíš, kamera stojí, běháš na 60 % rychlosti a nemůžeš sprintovat ani skákat. Půl sekundy až
sekundu jsi napůl slepý a napůl bezbranný. To je cena za každé kouzlo.

Z toho vyplývá dvojí:

**Balanc se dělá délkou gesta, ne čísly.** Složitější tvar = delší okno = větší riziko. Nemusí se to
dolaďovat, vyplývá to samo.

**Soupeř tvůj tah vidí.** Kreslená čára se vykresluje ve světě, takže protivník pozná, co chystáš, ještě
než to vypustíš. Vzniká tím čtení záměru a blafování — a je to ta nejcennější věc v celém návrhu.

---

## Jak se sesílá

Kreslí a posílá se **levým tlačítkem**, ruší **pravým**:

```
1.  držíš levé               → kamera zamrzne, myš se změní na pero
2.  kreslíš runu             → tah se vykresluje, soupeř ho vidí   (pravé = zrušit runu)
3.  pustíš levé              → runa se vyhodnotí a oznámkuje, kouzlo máš v ruce
4.  míříš, jak dlouho chceš  → crosshair má barvu kouzla, žádný časový limit
5a. klikneš levým            → kouzlo letí tam, kam míří crosshair (hned při stisku)
5b. klikneš pravým           → kouzlo zahodíš (DROPPED), ruka je prázdná
```

Míření je pořád jedno a to samé: z kamery jde paprsek dopředu a kde trefí, tam kouzlo letí.

(Do 14. 10. se kouzlo zahazovalo podržením levého 0,45 s, a proto i každé odeslání čekalo na puštění
tlačítka.) Dokud kouzlo držíš, **jen jdeš** (70 % rychlosti, animace chůze) a **nejde sprint** — buď
máš připravené kouzlo, nebo jsi rychlý, ne obojí.

Bariéra se staví gestem bloku (zvednout ruce, spustit), skok z běhu vpřed má vlastní animaci skoku z
běhu.

Když by čára z ruky narazila (třeba do hrany sloupu, kolem kterého kamera vidí), kouzlo vyletí z čáry
kamery vedle ruky — letí vždycky tam, kam ukazuje crosshair.

Kouzlo letí **z ruky na straně, kam kamera kouká přes rameno** — výchozí je pravá. **Kliknutí kolečkem
myši** přehodí kameru přes druhé rameno a kouzla pak letí z levé ruky (animace je zrcadlená).

**Zrušit kreslení** jde kdykoli **pravým tlačítkem** — nic se nesešle a nic se nespotřebuje. Stejně skončí
kreslení, když tě trefí vzduch. Co jsi stihl nakreslit, zůstane chvíli **viset ve vzduchu** a může to dokreslit
kdokoli — viz [Tři triky s runou](#tři-triky-s-runou-od-24-12-na-zkoušku).

---

## Gesta a kouzla

Symboly jsou **vikingské runy**, kreslené jedním tahem. Význam runy je ta mnemotechnika — hráč se učí
malou abecedu, ne pět náhodných čmáranic.

| runa | tvar | kouzlo | poškození | rychlost | vlastnost |
|---|---|---|---|---|---|
| **Kenaz** (pochodeň) | `<` | oheň | 16 | 26 m/s (tier I 34) | běžný útok |
| **Laguz** (voda) | stonek s větví | led | 22 | 17 m/s (tier I 24) | pomalé a tlusté, snadno se uhne; vždy zpomalí |
| **Sowulo** (slunce) | klikatice | blesk | 12 | 44 m/s | skoro se nedá uhnout, málo ubere |
| **Ehwaz** (pohyb) | `M` | vzduch | **0** | 30 m/s | odhodí — vytáhne z krytu, shodí rozkreslené kouzlo |
| **Thurisaz** (trn, obr) | stonek s trnem `þ` | země | 20 | oblouk (~1 s na 10 m) | hozená **přes kryt**, dopadne na crosshair, otřes kolem dopadu |
| **Uruz** (síla, vytrvalost) | brána `∩` se šikmou střechou | bariéra | — | — | zavře směr na 8 s, dokud ji zásahy neprorazí |

**Poškození ×1,5** (od 23. 10., `Health.DamageScale`). Čísla v tabulkách jsou základ. Všechno, co ubírá
životy (zásah, splash, hoření, magma, náraz do zdi, výboj bleskem do ledu), se při dopadu násobí 1,5.
Souboje byly moc dlouhé: čistý oheň nebo led (24 i s hořením) potřeboval na 100 životů pět zásahů, teď
tři. Poměry mezi kouzly zůstávají. Bariéra vydrží stejně jako dřív, protože má vlastní výdrž, ne životy. Léčivý pramen léčí pořád stejně. Nápověda ve hře ukazuje už vynásobená čísla.
Měřeno na 6 botech na Crossing (skill 60 %, každý běh ~3,6 min). Při ×1 bylo 5,5 smrti/min a od prvního
zásahu do smrti v průměru 42 s (medián 43 s). Při ×1,5 je to 7,0 smrti/min a průměr 31 s (medián 27 s).

**Vzduch nedává poškození, nikdy.** Kdyby dával, stal by se kouzlem na všechno. Takhle sám nikdy
nevyhraje, ale je u všech dobrých momentů — je to kouzlo, kterým soupeře **doručíš do svého ohně**.

Špatně nakreslený tvar prostě **nevyjde (fizzle)** a další runu jde začít až po 0,5 s. Dřív z něj létal náhodný „misfire“; ten je pryč —
odměnou za kreslení jsou jen tiery těch tvarů, které vyjdou.

Všechno jsou runy — kolečko pro bariéru nahradila Uruz, aby byla celá abeceda runová.

### Tiery

Jak dobře je runa nakreslená, dává kouzlu **tier I, II nebo III** (odfláknutá / průměrná / pečlivá).
Tier mění, **co kouzlo dělá**, ne jen kolik ubere — poškození samo roste jen málo: **I 1,0× / II 1,1× / III 1,18×**
(odhoz vzduchu 1,0 / 1,15 / 1,27×).

**Gesto určuje jen dvě věci: které kouzlo to je a jaký má tier (David, 23. 12.).** Jak velké runu nakreslíš ani jak
čistá je uvnitř svého tieru, nemění nic: stejné kouzlo na stejném tieru je pro všechny stejné. Do té doby velikost
tahu násobila dosah kouzla 0,7–1,4× a čistota plynule hýbala silou (0,8–1,2×) a odhozem (0,7–1,3×). Změřeno skutečným
tahem 105, 250 a 400 px, pokaždé čistě a sotva: plocha ohně II 1,75–3,50 m → **vždy 2,50 m**, stěna tieru II
2,65–5,29 m → **3,78 m**, oheň III 27,4–28,6 → **28,3**, vzduch II 13,2–14,4 → **13,8 m/s**.

| | I | II | III |
|---|---|---|---|
| **oheň** | zásah, rychlejší let, splash | + hoření na zasaženém (3/s na 2 s), plocha, odraz od zdi | + výbuch: všichni do 2,5 m kromě zasaženého dostanou polovinu zásahu (i autor), bariéru opotřebí 1,5× |
| **led** | zásah se zpomalením, rychlejší let, splash | + kluzká plocha | + zamrznutí na 0,6 s: nehýbe se ani neskočí, kreslit může |
| **blesk** | zásah, rychlejší let | + přeskočí na nejbližší jiný cíl do 6 m za polovinu; do země nechá **elektrickou plochu** (2,2 m, 4 s, nebere životy: kdo v ní stojí, nemůže kreslit a kouzlo v ruce mu každou sekundu spadne o tier) | + elektrická plocha se objeví přímo pod zasaženým |
| **vzduch** | odhoz, rychlejší let; **náraz do zdi** po odhozu (do ~2 m od ní) = 8 dmg a 0,4 s na místě | + updraft plocha (vlastní tě vyhodí až na 4 m: střecha, most); do ohně **ohnivá vlna** (oheň zmizí a 8 m po větru se převalí stěna plamenů, zapálí a odhodí každého v cestě, zastaví ji zeď); na ledu rozklouže lidi; ledovou stěnu **rozjede po větru** (5 m, beran) | + v jakékoli ploše **vzduchová bomba**: všechny v ploše a do 1,5 m od ní jednou hodí do jejího středu (i autora) — **po 0,4 s**, aby se dalo uhnout; ledová stěna ujede 8 m a zmrazí |
| **země** | kámen s **otřesem** (2 m: až 55 % zásahu, vyhodí kousek do vzduchu, i autora) | + **kamenná ohrada** po okraji otřesu (6 s, jen na zemi): nedá se projít, jen přeskočit, zastaví nízké střely; do ohně **magma**, do vody **bahno**, led a elektrickou plochu rozbije | + větší otřes (2,8 m), **srazí** každého v něm na 0,5 s a **přeruší kreslení**; přímý zásah postaví ohradu **kolem zasaženého** |
| **bariéra** | stěna (8 s) | větší stěna (1,35× šířka), víc výdrže | **kopule** kolem tebe na 6 s, chodí s tebou, tvoje kouzla propouští, cizí zastaví |

Vzduch má od 14. 11. navíc dvě podoby podle toho, kam míříš, na každém tieru: na zem před sebe **vír**
(stáčí střely), pod vlastní nohy **skok** — viz oddíly Vír a Vzdušný skok.

- **Tier I je rychlá střela**: letí rychleji (oheň 34, led 24, blesk 52, vzduch 38 m/s), ale nezanechá
  žádnou plochu, odraz ani kombinaci (voda, ohnivá vlna...). Oheň a led tieru I mají **splash**: když
  dopadnou na zem, zeď nebo bariéru (ne do člověka), každý do 2 m dostane až 30 % zásahu (uprostřed
  nejvíc, na kraji nic), **i autor**. Zeď nebo bariéra mezi tím ho zastaví. Splash nesnižuje tier
  drženého kouzla a nic nezapaluje ani nezpomaluje.
- **Cooldown 2,5 s na prvek**: stejný prvek jde vytvořit znovu až 2,5 s po minulém odeslání. **Runa
  prvku, který má ještě cooldown nebo je zamčený, nevznikne** — po dokreslení se ukáže „FIRE NOT READY
  1,2 s“ (resp. LOCKED), soupeř nad tebou vidí NOT READY a čas kreslení je pryč: kdo nesleduje panel,
  platí. Čára při kreslení zčervená a dlaždice v panelu má červený rámeček, když by runa takhle nevyšla.
  Runa dokreslená do 0,4 s před koncem cooldownu ještě vznikne (a odešle se, jakmile to jde). Ostatní
  prvky jsou volné: Kenaz–Kenaz–Kenaz nejde, Kenaz–Sowulo–Kenaz ano. (Do 13. 10. 2 s a runa vznikla
  vždy, čekalo se jen s odesláním.) Blesk do ledu se vybije na každém tieru — je to jeho hlavní použití.
- **Globální cooldown (GCD), jako ve WoW, zvlášť pro každý druh kouzla:** po odeslání **útočného**
  kouzla (oheň, led, blesk, vzduch) nejde 1,5 s poslat žádné jiné útočné (do 13. 10. 1,3 s). GCD
  **nebrání vytvořit** runu, jen ji poslat. **Obranná** (bariéra) mají
  vlastní GCD, takže obrana nikdy nečeká na rytmus útoku; **speciální** (portál, zatím není) taky.
  Kreslit a držet jde i během GCD — další runa se kreslí v pauze a posílá na jejím konci. Klik v
  posledních 0,4 s se zapamatuje a kouzlo odletí samo, jakmile to jde (jako spell queue ve WoW).
  Proč: s pěti prvky na vlastních cooldownech bylo vždycky něco připravené a v šesti lidech vyhrávalo
  střílet cokoli. Panel kouzel ukazuje i GCD (sweep bez čísla).
- **Vzduch přeruší kreslení** při každém zásahu, na každém tieru.
- **Zámek školy (jako ve WoW):** když tě přeruší cizí kouzlo (zásah vzduchem, šokové pole) a z toho, co už
  máš rozkreslené, jde poznat, která runa to je, ten prvek se ti **zamkne na 3,5 s** — nad hlavou se ukáže
  „INTERRUPTED – FIRE LOCKED“ a v panelu kouzel červené „LOCKED“. Runa se čte stejně, jako ji čte soupeř: hotová
  runa podle sebe, rozkreslená podle prvních čar, a jen když jedna runa sedí jasně líp než ostatní
  („<“ je oheň, i když blesk začíná stejně). Přerušení moc brzy nezamkne nic — přerušit pozdě, když je
  runa vidět, se vyplatí víc. Menu, smrt ani šplhání nic nezamykají.
- **Tier III v ruce vydrží 4 s**, pak spadne na tier II (proužek pod názvem ukazuje, kolik zbývá). Jinak
  by se vyplatilo kreslit v klidu za krytem, dokud nepadne III, a s ním chodit. Tier II vydrží napořád.
- Tier je **vidět nad hlavou** — „FIRE III“; když spadne, objeví se „FIRE II“.
- **Zásah sráží tier kouzla v ruce.** Když tě cokoli trefí přímým zásahem, kouzlo, které držíš, klesne o
  tier; kouzlo s tierem I zmizí (LOST). Stání v ploše ani hoření se nepočítá.

V menu je **„How to play“** — ovládání, pravidla a všechna kouzla s runami a tiery. V nastavení je
hlasitost celé hry a zvlášť hlasitost kouzel (výchozí 70 %).

Dole uprostřed je **panel kouzel** jako ve WoW (`F6` ho schová): dlaždice pro každé kouzlo, útočná
pohromadě, obranná zvlášť (speciální, až budou, jako třetí skupina). Runy na dlaždicích kreslí skutečné
rohy šablon rozpoznávače, takže panel je zároveň tahák. Co ukazuje:
- **tmavá ručička** (čtvercový sweep po směru hodin od dvanácté), dokud kouzlo nejde poslat; **číslo**
  uprostřed = vlastní cooldown prvku nebo zámek. Jen **GCD** je sweep **bez čísla** (jako ve WoW),
- **červeně a LOCKED** — prvek zamčený přerušením,
- **zlatý rámeček a tier** (I/II/III) — kouzlo v ruce, nad ním **QUEUED**, když čeká odeslání,
- **bílý rámeček** — runa, kterou právě kreslíš, se teď čte jako tohle kouzlo,
- **záblesk** — cooldown právě skončil.

---

## Kde se dá člověk trefit (od 16. 10.)

**Kouzlo trefí tělo, ne kolizní kapsli.** Postava chodí s kapslí 0,4 m × 2 m (kvůli rohům a schodům) a
kouzla dřív trefovala tu — i s poloměrem koule kouzla navrch: led, který proletěl 0,9 m od páteře, zasáhl,
a na obrazovce bylo jasně vidět, že minul. Teď se zásah počítá proti **tělu z kostí postavy**, které se
hýbe s animací: trup (0,17 m), hlava (0,12 m), paže, předloktí s dlaní, stehna, lýtka a chodidla —
kapsle mezi klouby. Kouzlo proti člověku navíc počítá jen se svým **jádrem**: nejvýš 0,3 m (vzduch
0,45 m), proti zdi, bariéře a ledové stěně dál celou koulí. Plochy, výbuchy a splash dál berou blízkost
(kolizní kapsli) — u nich jde o to být poblíž.

Změřeno (bot z boku, 8 m, tier II): oheň a led zasáhnou do 0,64–0,74 m od středu hrudi (ruka visí kousek
od těla — zásah do ruky je zásah), blesk do 0,52–0,62 m, vzduch do 0,80–0,90 m. Dřív oheň 0,78 m, led
0,95 m a vzduch 1,1 m od osy, ať tělo stálo jakkoli. V tréninku jde hitbox ukázat (`Hurtbox.Show`).

**Cvičné figuríny** (jen v tréninku) jsou od 16. 10. **stejná postava jako hráči a boti** místo červených
kapslí: stojí v klidu otočené k tobě, trefují se stejným hitboxem z kostí (zepředu do ~0,65 m od hrudi
pro oheň — paže visí u těla), při zásahu krátce zbělají, po zabití padnou smrtelnou animací a za 3 s
vstanou. Boti je ignorují (cílí jen na hráče). Bez balíku postav (klon z repozitáře) zůstanou kapslemi.

**Prověrka zásahů (23. 10.; hlášení: „občas střela proletí nepřítelem, hlavně když na něj letí víc věcí
najednou“).** Co se změřilo:
- **Tvar hitboxu:** pokrývá vidět tělo. Z 3200 náhodných bodů povrchu postav (stojí, běží, kreslí)
  koule 0,3 m minula 4, o 2–6 cm u chodidel.
- **Salva:** 96 střel ze 24 stran najednou na stojící tělo zasáhlo všech 96. Souběh střel nic nerozbíjí.
- **Velikost střel:** jádro střel je vidět zhruba 0,5–0,6 m velké, tedy jako zásahová koule.
- **Hlídač v souboji 6 botů:** sledoval každou střelu, která vletěla do těla a letěla dál. Za 205 s a 260
  střel neprolétla žádná živým nepřítelem, ale tři proletěly mrtvým.

Našly se dvě chyby:
1. **Mrtvé tělo propouštělo kouzla.** Zabitý ještě asi 1,6 s stojí a vrávorá, padá až mezi 1,6 a
   2,3 s. Kód ho od první chvíle bral jako vzduch, takže všechno, co k němu ještě letělo, jím viditelně
   proletělo. Čím víc lidí střílí na jednoho, tím častěji. Teď **tělo zastaví kouzlo, ať je živé, nebo
   mrtvé**. Mrtvému nic neudělá (žádné poškození, hoření ani odhoz) a zásah se nepočítá. Oheň III
   vybuchne a země udělá otřes, jako by dopadla. Projít mrtvým tělem jde dál (nemá kolizní kapsli).
2. **Kostra mimo záběr hostitele zamrzla.** Animátor postav měl výchozí `CullUpdateTransforms`, takže
   na stroji, který rozhoduje zásahy (server), se kosti nehýbaly u těla, které žádná kamera neviděla.
   Kdo umřel na očích a vstal mimo ně, měl hitbox pořád v póze mrtvého na zemi (hlava 0,6 m místo
   1,6 m), dokud se hostitel neotočil. Střely druhých hráčů a botů na něj letěly nad ním. Teď
   `AlwaysAnimate` (nastaví `Hurtbox`). Ověřeno: po respawnu mimo záběr hlava 1,66 m.

**Druhá prověrka (25. 10.; hlášení: „u botů v chaosu občas něco proletí skrz“).** Našly se další dvě chyby:
3. **Zadrhnutý snímek.** Zásah do těla se počítal po bodech na dráze, kterou střela urazí za snímek, a bodů
   bylo nejvýš 24. Když hra na chvíli zadrhne (první výbuch, úklid paměti, web pod zátěží), snímek trvá až
   třetinu sekundy a blesk za něj uletí až 17 m. Body pak byly od sebe dál, než je tělo široké.
   - Testem 600 drah, které tělo prokazatelně protínají, starý výpočet minul: 0,3 % při kroku 0,9 m,
     3,2 % při 10 m a 11,2 % při 17 m.
   - Teď se každá část těla počítá přesně jako kapsle proti celé dráze koule: kde se jí poprvé dotkne
     (`Hurtbox.FirstContact`). Výsledek je 0 minutých drah při jakékoli délce kroku a žádný falešný zásah.
4. **Panák: nohy nešly trefit, když střela přišla z dálky.** Rychlé předvyřazení počítalo střed těla od
   počátku objektu, a ten má panák v pase, ne u nohou. Dráhy u holení proto zahodilo (2,9 % drah). Teď se
   počítá od trupu.

Ověřeno v chaosu: 6 botů, 182 s, 145 umělých zadrhnutí po 60–300 ms, 97 kroků střely delších než 2 m.
Hlídač kontroloval celou dráhu mezi snímky, ne jen místa, kde je střela vidět. Výsledek: 0 průletů živým
nepřítelem, mrtvým i spoluhráčem. Kontrola, že hlídač funguje: se třemi boty v jednom týmu zachytil
průlet spoluhráčem při kroku 5,9 m.

Co vypadá jako průlet, ale je pravidlo:
- v týmové hře střely **spoluhráčem proletí**;
- nad **updraftem** se střela zvedne a přeletí;
- **bot uhne**: úkrok na poslední chvíli, koule mine o kousek a její záře přes tělo vypadá jako zásah;
- **na serveru** (ne ve vlastní hře) jsou i boti vzdálení, takže se projeví zpoždění sítě.

Co zbývá: zpoždění sítě. Host rozhoduje zásah podle toho, kde cíl je teď. Hráč připojený přes síť ho ale
vidí pozadu, takže na běžící cíl musí mířit víc dopředu. **Změřeno 23. 12.** (`Tools/Arena/Build Lag Server`
a `LagAudit`: server ve vlastním procesu, host v editoru, oba přes Relay, ping 73 ms, bez asistenta míření):
- cíl je vidět o **134–142 ms** pozadu — 0,7 m u běžícího, 1,0 m u sprintujícího;
- kdo míří přesně podle letu kouzla, trefí běžícího bleskem 1 ze 4 a ohněm 2 ze 4; 4 ze 4 až s předstihem
  **navíc 0,10–0,20 s**;
- z toho asi 85 ms dělá vyhlazování, ne ping. Od 23. 12. je naše vlastní (`MotionPlayback.Least`), se stejným zpožděním
  jako předtím v knihovně. Méně by šlo jen za cenu toho, že špatná síť bude na pohybu zase vidět.
Zpětná kompenzace (lag compensation) zatím není.

## Když kouzlo netrefí člověka

Jedno gesto dává několik efektů — rozhoduje, **do čeho kouzlo dopadne**. Nic nového se neučí: oheň pálí,
led klouže, blesk se uzemní, vzduch zvedá.

| | do soupeře | do stěny | na zem |
|---|---|---|---|
| **oheň** | 16 | odrazí se jednou, zbyde 80 % | hořící plocha — 2,5 m, 5 s, 3/s |
| **led** | 22 + zpomalení na 50 % na 1,2 s (každý tier) | nic | **kluzká plocha** — 3 m, 6 s |
| **blesk** | 12 | nic, uzemní se | tier I nic, od II **elektrická plocha** — 2,2 m, 4 s; do ledu nebo vody výboj na každém tieru |
| **vzduch** | odhoz + **shodí rozkreslené kouzlo** | výbuch 3 m, odfoukne od stěny | vzdušný proud — 2 m, 5 s, vyhodí ~2 m |
| **země** | 20 + otřes kolem | otřes u stěny | otřes + ohrada (od II, ne na kamenech a zdech) |

**Led je kluzký, ne pomalý.** Rychlost zůstává, mizí přilnavost: rozběhnout se, zabrzdit i zatočit jde na
12 % obvyklého. Kdo na led vběhne, klouže dál tím směrem, kterým šel — z plného běhu zastaví za 0,9 s
místo 0,1 s. Ve hře o uhýbání je to kontrola: na ledu se neuhýbá.

## Kombinace

Kombinace vznikají **postupně**: jedno kouzlo leží na zemi, druhé do něj přiletí. Žádné dvojité
seslání — ta prodleva mezi dvěma casty je ta dovednost, soupeř vidí plochu, vidí tě kreslit a má čas odejít.

**Blesk do ledu** — celá ledová plocha se nabije a každý, **kdo se jí dotýká**, dostane **40 × síla
tahu** (čistě nakreslený blesk 52). Stačí trefit led, nebo někoho, kdo na ledu stojí. Kdo zrovna
vyskočil, tomu se nic nestane. Platí i pro toho, kdo led položil. Je to nejsilnější kombinace ve hře
schválně: stojí dva casty, dvě zranitelná okna, a cíl měl vteřiny na to z ledu slézt.

*Ověřeno měřením: panák na ledu dostal přesně 53,4 (40 × 1,335).*

Ostatní kombinace — vždy jedno kouzlo leží, druhé do něj přiletí:

| co leží | co přiletí | výsledek |
|---|---|---|
| led | oheň | **voda** — nekluže, nepálí, ale **vede blesk** úplně stejně jako led |
| oheň | led | **voda** (led oheň uhasí) |
| voda | oheň | oheň zhasne, voda zůstane |
| voda | led | voda **zase zmrzne** na led |
| voda | blesk | nabije se jako led |
| oheň | vzduch | **ohnivá vlna**: plocha zmizí a 8 m po větru se převalí stěna plamenů — zapálí a odhodí každého v cestě, zastaví ji zeď |
| led | vzduch | kdo stojí na ledu, **odletí po něm** ve směru větru, až za jeho kraj |
| ledová stěna | vzduch | **beran**: stěna se rozjede po větru (II 5 m, III 8 m) a smete, kdo jí stojí v cestě — viz Ledová stěna |
| vír | oheň, led, vzduch | střela se **stočí** jinam a patří tomu, kdo vír postavil — viz Vír |
| oheň | země | **magma**: pálí 1,6× víc a 7 s |
| voda | země | **bahno**: chůze na 45 %, 8 s |
| led, elektrická plocha | země | rozbije je (uzemní) a postaví kolem nich **ohradu** |

Voda vzniká jen takhle, žádná runa ji nedělá. Kombinace spočítá hostitel a ostatním pošle, jak teď
vypadá zem.

**Vzdušná plocha je clona.** Střely, které letí nad ní (do výšky 4 m), stočí nahoru a minou — všechny,
i vlastní. Rychlý blesk jen trochu, pomalý led úplně. *Ověřeno: oheň přes vzdušnou plochu panáka minul,
stejná rána bez ní ubrala 29,4.*

Záměrně nemá každé kouzlo všechno. Dvanáct efektů by byla polévka.

**Každá plocha dělá jednu věc, kterou žádná jiná nedělá** (19. 10.: oheň, blesk i země ubíraly za sekundu
a výběr mezi nimi byl nudný):

| plocha | co dělá |
|---|---|
| oheň | **jediná, která bere životy** (3/s) |
| led | **klouže** — bere přilnavost; mokrý na něm přimrzne |
| vzduch | **vyhodí** do vzduchu a **odkloní střely** nahoru |
| blesk | **proti kouzlení** — nekreslíš a kouzlo v ruce se vybíjí, životy nebere |
| země | **terén** — kamenná ohrada, přes kterou se nedá projít ani střílet nízko |

**Proč zrovna tak.** Oheň se odráží, aby šlo trefit někoho za krytem — kolem rohu. Blesk do zdi nedělá nic,
protože se mu skoro nedá uhnout, a jeho cenou je, že musí trefit člověka — nebo led. Vzduch vyhazuje
z krytu i do vzduchu, a kdo letí, letí po předvídatelné dráze — tam ho najde blesk. A led bere
schopnost uhýbat, takže kdo na něm kreslí, je terč; a je to plocha, na kterou blesk čeká.

**Pravidla, aby to drželo:**

- **Plocha nikdy nedá víc než přímý zásah** — kromě magmatu (celých 7 s ubere 50; výjimka,
  kterou David 23. 12. nechal: jsou na ni potřeba dvě kouzla). Kdo stojí v ohni celých 5 s, dostane 15 — míň než přímých 16.
  Platí to při každé kvalitě, protože hoření roste s tierem stejně jako zásah.
- **Plochy žijí 5–6 s a každý hráč smí mít dole nejvýš dvě.** Třetí smaže tu nejstarší — aby se
  aréna za půl minuty nezměnila v kaši, kde nikdo neví, na čem stojí.
- **Stěna, nebo zem, rozhoduje sklon povrchu.** Co míří nahoru, je zem; zbytek je stěna.
- **Na zem kouzlo dopadne tam, kam míří jeho střed** — tedy tam, kam míří crosshair. Dřív velké kouzlo
  (hlavně vzduch) škrtlo okrajem o zem o 2–4 m dřív a do cíle nedoletělo.
- **Lidi a bariéry zasahuje celou šířkou, mapu jen jádrem (0,12 m).** Kouzlo těsně kolem sloupu nebo
  přes hranu krytu proletí; do člověka stačí trefit okrajem.
- **Kombinace stačí, když se kouzlo plochy dotkne** okrajem, nemusí trefit středem.
- **Plochy zasáhnou i toho, kdo je seslal.** Oheň pod vlastníma nohama není zadarmo.
- **Vzdušný proud vyhodí každého jen jednou**, jinak by z plochy byla trampolína.
- **Velikost ploch ani střel na tahu nezávisí** (od 23. 12.) — dává ji kouzlo a tier.
- **Plocha končí na hraně toho, na čem leží.** Dopadne-li kousek od kraje platformy, je u kraje
  rovně uříznutá a nevisí do vzduchu — a kdo stojí dole pod hranou, toho nezasáhne.
- **A končí u zdi (od 23. 12.).** Podlaha pod zdí pokračuje a plocha dřív s ní: oheň u metrové zdi pálil toho,
  kdo stál za ní, v plné síle (24,7 za 5 s, teď 0). Bariéra a ledová stěna ji neříznou — přijdou a odejdou,
  zem zůstává.
- **Oheň na zemi bariéra zastaví (David, 23. 12.).** Hořící plocha, magma ani ohnivá čára nepálí toho, kdo má mezi
  sebou a jejím středem stěnu, ani nikoho uvnitř kopule — i když hořely dřív, než bariéra vznikla. Plameny v tom místě
  zhasnou a s koncem bariéry se vrátí; žhnoucí praskliny na zemi zůstanou vidět, jen nepálí. Dřív pálily dál: 24,7 za 5 s, teď 0. Stojí-li střed ohně na tvé straně stěny,
  stěna nepomůže.
- **Kryt platí pro každý výbuch (od 23. 12.).** Splash, otřes i výbuch ohně III zastaví zeď, bariéra a kopule. Ledová
  stěna taky, i když ji ten kámen právě rozbíjí — ale jen jednou, pak už tam není.
  Výbuch ohně III dřív prošel vším: 14 životů mágovi uvnitř vlastní kopule.
- **Vzduch do zdi odfoukne jen ty na straně, kam dopadl (od 23. 12.).** Kdo stál za zdí, toho to dřív přitáhlo
  na její zadní stranu a dostal náraz za 12.
- **Plocha leží na kopci jako na kopci.** Na nerovné zemi (tráva ve Valley, rampa) kopíruje terén a
  zabírá ho celý; utne ji jen schod nebo hrana (víc než ~40° mezi dvěma body čtvrt metru od sebe).
  Kdo v ní stojí, se počítá podle výšky plochy tam, kde stojí. (Do 13. 10. byla plocha placatý disk,
  na svahu ji kopec napůl zakryl a ořízla se na pruh; navíc střela, která trávu jen škrtla, ji brala
  jako zeď — oheň se od trávy odrazil a žádná plocha nevznikla.)
- **Výbuch u stěny slábne se vzdáleností.** Kdo se o zeď opírá, dostane plnou sílu; kdo stojí dva metry
  opodál, jen štulec.

**Asistent míření (od 16. 10.) — jen pro hráče, ne pro boty.** Střela, která by o kousek minula
nepřítele, se k němu jemně stočí. Bere jen cíl, který je od střely nejvýš **10 m**, skoro přímo před ní
(do **10°** od směru letu), na volno (zeď, bariéra, ledová stěna nebo někdo jiný mezi = nic) a není
spojenec ani sesílatel. Stáčí se **nejvýš o 0,45° na metr letu** a **nejvýš o 4,5° za celý let** — po
metrech, ne po sekundách, aby pomalý led nedostal víc pomoci než rychlý blesk (jinak by se mu nedalo
uhnout). **Obloukem:** na okraji dosahu (10–8 m) se rozjíždí, pak zatáčí stálou mírou, a jak se střela
k cíli stáčí, zatáčí čím dál míň — žádný zlom, žádná ostrá zatáčka. Míří na střed trupu.

Změřeno (17. 10., figurína s tělem a hitboxem z kostí, tier II, přímý zásah — o kolik dál od středu ještě
trefí): z 6 m +0,1 m, z 8 m +0,2 m, z 10 m +0,28 m; střela se stočí celkem nejvýš o 2,6–3,9°; stejně pro
oheň, led i blesk. (16. 10. bylo 14° / 0,7° na metr / 7° — stáčelo se to moc viditelně, ubráno o třetinu.)

**Proč ne boti:** boti střílejí zblízka a zhruba na cíl, takže jim asistent dával skoro všechno — šest
botů na 60 % z 43 % zásahů na 61–66 % (při dvojnásobné síle) a ještě 57 % při poloviční, i s horší
mušku. Jejich obtížnost je vyladěná na jejich vlastním míření; asistent je pro ruku člověka, jako v
každé střílečce. Mezi lidmi ho mají všichni stejně.

**Značka při míření — jen v tréninku, a jen co kouzlo v ruce na svém tieru opravdu udělá.** Dokud držíš
nakreslené kouzlo, ukazuje, co se stane tam, kam míříš (od 15. 10. podle tieru — tier I plochu nedělá,
tak ji ani neukazuje):

- **zem:** oheň a led od II kruh budoucí plochy, oheň III k tomu kruh výbuchu (2,5 m); blesk od II kruh
  elektrické plochy; vzduch od II kruh updraftu, na III mířený do plochy kruh dosahu vzduchové bomby;
  tier I nic (ani splash — kruh na zemi se četl jako plocha),
- **stěna:** oheň od II čára odrazu; vzduch kruh výbuchu u stěny (každý tier, leží na zdi, proto je
  svislý); jinak nic,
- **země** kamkoli: kruh otřesu; od II, kde se ostny položí, místo něj jejich oříznutý obrys (stejně velký).

Slouží k naučení. **Ve hře s jinými hráči se neukazuje** — odhadnout odraz a dosah z geometrie je
součást dovednosti. Ve všech hrách zůstává jen 2D obrys ledové stěny a ohnivé čáry u nohou — to je o tom,
kam TY dáváš své kouzlo.

## Bariéra

Deska krytu postavená ve směru míření. **Blokuje z obou stran**, i vlastní kouzla. Střely se o ni
**zastaví, neodráží se** — bariéra, která by vracela oheň střelci, by byla odměna za to, že na tebe
někdo střílí.

Staví se na podlahu, na které stojíš, 2,4 m před tebe (od 23. 12.: dřív ji někdo stojící na tom místě zvedl na
svou hlavu, 1,9 m nad zem, a pod mostem vyrostla na mostě).

**Opotřebovává se.** Každý zásah ubere tolik, kolik by dal hráči, krát podle prvku:

| prvek | krát | čistý zásah ubere |
|---|---|---|
| oheň | 1,5 | 26 (III 42, výbuch 1,5×) |
| led | 1,0 | 24 |
| země | 1,3 | 29 |
| blesk | 0,5 | 7 |
| vzduch | vždy 3 | 3 |

(Změřeno 23. 12. na tieru II; do té doby tu stála čísla z doby, kdy oheň ubíral 22 a led 30.)

Výdrž je **90** (do 14. 10. 60) krát tier: stěna tieru I 0,8× (72), tieru II 1,4× (126), kopule 1,6×
(144). Stěna stojí **8 s** (dřív 6), kopule **6 s** (dřív 4,5). Bariéra je od teď ten silný, vytrvalý
kryt — rychlý a křehký je ledová stěna (níž). Jak ubývá, bledne — soupeř vidí, že ještě jeden oheň a je
pryč. **Jedna na hráče**: nová zruší starou.

## Ledová stěna

**Led zamířený na zem blízko před sebe nevyletí, ale vyrazí ze země jako stěna ledových hrotů.**
Spouštěč: zaměřovač na zemi (ne na člověku, zdi ani římse) do **4,5 m** od tvých nohou (vodorovně); ta
zem smí být nejvýš 1,5 m nad tebou a **až 8 m pod tebou** (od 19. 10.: ze zdi nebo římsy dolů na zem pod
ní); blíž než 1,6 m se stěna posune na 1,6 m, aby nevyrostla skrz tebe — kromě místa víc než 2 m pod
tebou, to skrz tebe vyrůst nemůže.

**Jen tak široká, jak je podlaha (od 19. 10.).** Stěna (i ohnivá čára) se před postavením „ohmatá“ po své
délce na obě strany: skončí, kde podlaha končí, kde je schod nebo hrana (víc než ~12 cm na 10 cm) a kde
stojí něco pevného. Na hřebeni zdi 1 m širokém je stěna 1 m široká, na 5 m dlouhém hřebeni přes něj nejvýš
5 m a posune se, aby na něm celá stála. Nejkratší 0,5 m. Stejně to spočítá každý počítač i obrys na zemi
v náhledu. Když to platí, u drženého ledu
svítí **„WALL“** a na zemi leží **2D obrys plochy**, kterou stěna zabere (jen půdorys po terénu, žádný
rám do výšky — ten nešel poznat a stěna tak vysoko pokaždé nevyroste) — ve všech hrách, ne jen v tréninku,
aby stěna nikdy nebyla nechtěná.

- **rychlá a křehká:** stojí hned, **první zásah jakýmkoli kouzlem ji roztříští** (i tvým — je pevná z obou
  stran), po **6 s** sama roztaje do země,
- **jednou ochrání:** kámen ji rozbije, ale otřes z té rány za ni nepustí (David, 23. 12.; dřív 9,5 poškození a vyhození),
- **pevná:** zastaví kouzla, lidi i pohled (runa ani jméno přes ni nejsou vidět),
- **stojí tvůj led:** spotřebuje cooldown ledu i útočné GCD — volíš mezi útokem a krytem,
- **velikost podle tieru:** I 2,0 × 1,7 m (kryt v podřepu), II 2,8 × 2,3 m, III 3,4 × 2,6 m,
- **oheň do ní:** roztaví ji a zůstane po ní **voda** (vede blesk) — oheň do ledu jako všude jinde; voda
  leží **oválem podél stěny** (na každém konci o 0,3 m delším než stěna, 0,9 m na každou stranu od ní),
- **boti** ji stavějí, když je někdo ostřeluje a jsou zranění (2,6 m před sebou, směrem k útočníkovi).
- **vzduch do ní (od 14. 11.): beran.** Vzduch tieru I ji jen rozbije jako každé kouzlo. Od tieru II ji
  nerozbije, ale **pošle ji po větru** (směr letu vzduchu, 10 m/s): tier II **5 m**, tier III **8 m**. Zastaví
  ji mapa (zeď, sloup, bariéra), hrana (pád přes 1,5 m) nebo konec dráhy a tam se roztříští. Kdo jí stojí
  v cestě, toho jednou **odhodí** po větru (9 m/s; náraz do zdi je slam toho, kdo vzduch poslal — ale jen
  tam, kde beran sám ubírá, tedy ne v prvním metru jízdy) a
  **zpomalí** jako led (50 % na 1,2 s; tier III místo toho **zmrazí** na 0,6 s). **Ubere podle toho, jak
  daleko dojela:** do 1 m nic, pak lineárně až plných **20** (po násobku 30) od 5 m. Kdo stojí hned za
  vlastní stěnou, je vyhozen z krytu, ale nezraněn — jinak by stěnu nikdo nestavěl (David, 14. 11.).
  Rozjetá stěna už není kryt (střely jí proletí). Platí pro kteroukoli stěnu, vlastní i cizí; vzduch
  dál sám neubírá, ubírá led. Nepřerušuje kreslení a nesráží tier v ruce. Tým toho, kdo foukl, je ušetřen.

  *Změřeno (figurína, stěna 3 m před sesilatelem):* 1,2 m a 2 m za stěnou 0; 3 m 4,5; 4 m 9,5; 5 m 14,6;
  6 m 19,6; tier III v 8 m 20, v 9,5 m už nedosáhne. *Na botovi:* 1,5 m za stěnou 0 poškození, odnesen
  2,4 m, zpomalen 1,2 s; ve 4 m 10,5; tier III v 6 m 20 a zmrazen. Tier II dosáhne na člověka nejdál
  asi 5,9 m za stěnou.

**Co je pevné:** neviditelný kvádr šířky a výšky stěny (mezi hroty se nedá prostřelit) a navíc **každý
hrot ve svém vlastním tvaru** — hroty vykloněné dopředu, do stran nebo jehly tieru III nad kvádr. Střela
se zastaví o led, který vidíš, a zásah kteréhokoli kusu je zásah stěny (roztříští ji celou). Při tání
klesá i neviditelný kvádr.

Vzhled: hroty a ledový materiál z balíku Stylized AoE (pointy rock), vyrážejí ze země od středu ke
krajům za ledovým výbuchem z téhož balíku; při rozbití se rozletí na střepy s ledovou explozí. Bez
balíku (klon z repozitáře) vlastní jednoduché krystaly.

## Ohnivá čára

**Oheň zamířený na zem blízko před sebe nevyletí, ale zapálí na zemi čáru napříč** — ohnivá obdoba ledové
stěny, jenže **nic nezastaví**. Spouštěč je stejný jako u stěny (do 4,5 m od nohou, i dolů ze zdi, ne blíž
než 1,6 m) a stejně se ořízne na šířku podlahy;
u drženého ohně svítí **„LINE“** a na zemi leží 2D obrys čáry.

- **kdo jí projde, hoří** jako po zásahu tierem II (3/s na 2 s) — a znovu každou **1 s**, co v ní stojí;
  přeskočit se dá, spojenci ani autor nehoří,
- **délka podle tieru:** I 3 m, II 4,5 m, III 6 m; šířka 0,8 m, plameny do 1,8 m, hoří **4 s**,
- **stojí tvůj oheň:** cooldown ohně i útočné GCD jako výstřel,
- **čára přes průchod = dveře, za které se platí** — nebo zeď, za kterou soupeř nepůjde,
- **boti** ji kladou mezi sebe a soupeře, když se k nim blíží nebo když jsou zranění.

Vzhled: **stěna ohně složená z efektů balíků** — plameny ohnivé koule (Stylized VFX) stoupají z pásu
podél čáry, nad nimi žhavý kouř z jejího zásahu, jiskry a měkká záře na zemi z AoE ohně (žádný ostrý
obdélník). Čára se zapálí od místa dopadu ke krajům za ¼ s s ohnivým „vuuf“, svítí oranžovým světlem a
plameny sahají zhruba do výšky ramen. Kousek, který by stál ve zdi, se vynechá. Složené to je v
Tools/Arena/Assign Fire Line Effects (prefab v Assets/Vefects/_MageCast/FireLine, mimo repozitář); bez
balíků jednoduché plameny nad pásem uhlíků. Hořící člověk má plameny po celou dobu hoření (efekt z
anime balíku je jen krátký záblesk, tady hoří ve smyčce).

## Vír (od 14. 11., na zkoušku)

**Vzduch zamířený na zem blízko před sebe nevyletí, ale postaví tam vír** — vzdušná obdoba stěny a čáry.
Spouštěč je stejný (zem do 4,5 m od nohou, ne blíž než 1,6 m; kamera skloněná zhruba 20–45°), u drženého
vzduchu svítí **„VORTEX“** a na zemi leží kruh jeho dosahu, ve všech hrách.

- **nikoho a nic nezastaví.** Sloup o poloměru **1,5 m** a výšce 3,5 m; lidi jím projdou,
- **střelu, která do něj vletí, stočí** — oheň, led (i vodu) a vzduch. Vždy **doprava** (vír se točí po
  směru hodin při pohledu shora), o úhel podle tieru: **I 60°, II 120°, III zpátky na místo, odkud střela
  vyletěla.** Žádná náhoda: kam střela půjde, je geometrie (odkud přiletěla + úhel tieru),
- **stočená střela patří tomu, kdo vír postavil:** jeho kill, jeho tým ušetřen, a původního střelce už
  trefit může. Asistent míření ji dál neohýbá,
- **oheň z víru vyletí rozfoukaný:** o 30 % větší a o 20 % silnější,
- **trvá jen chvíli:** I 1,2 s, II 1,6 s, III 2,0 s. Stojí vzduch (cooldown 2,5 s) i útočné GCD,
- **co ho obejde:** **blesk** proletí (je moc rychlý), **kámen** do něj spadne shora, plochy na zemi
  fungují dál, a dá se obejít ze strany (kryje jen to, co letí přes kruh),
- **stáčí i tvoje vlastní střely** — zpoza víru se nestřílí,
- **žádná střela se nestočí dvakrát** (ani druhým vírem),
- **jeden na hráče**, nový zruší starý. Boti ho zatím nestavějí.

Vír stojí na každém počítači od času odeslání podle hodin serveru, takže střely chytá všude stejné;
střela se chytá na celé dráze kroku (zadrhnutý snímek ji neprotáhne skrz).

*Změřeno (střelec 6,5 m před vírem, cíl 2,6 m za ním):* bez víru oheň cíl trefil; s vírem I/II se oheň
stočil o 60°/120° a cíl nedostal nic; s vírem III se vrátil na místo výstřelu a střelce zasáhl
(41 místo 36, rozfoukaný). Led a vzduch o 120°. Blesk a kámen prošly a trefily.

Vzhled je vlastní (žádný balík víry nemá): průsvitné pásy větru stoupající trychtýřem, kruh dosahu na
zemi, unášený prach; zvuk vzduchové plochy z balíku, potichu.

**Otevřené:** vzdušná plocha (updraft) pořád odklání střely nahoru. Návrh je nechat odklánění jen víru
a ploše jen vyhazování lidí — rozhodne David, až vír vyzkouší.

## Vzdušný skok (od 14. 11., na zkoušku)

**Vzduch zamířený na zem pod vlastní nohy (blíž než 1,6 m, kamera skloněná 50° a víc) tě odpálí.** U
drženého vzduchu svítí **„LEAP“** a kolem nohou je kroužek. Musíš stát na zemi (ve vzduchu letí vzduch
dolů jako střela, jako dřív).

- **ve stoje (žádná klávesa směru): rovně nahoru** — tier I 2,6 m, tier II a III **4 m** (střecha, most),
- **se směrem na klávesách: nižším a delším obloukem tím směrem** — I 2,0 m vysoko a 4,8 m daleko,
  II 2,4 m a 7,0 m, III 2,4 m a 9,4 m (změřeno). Jde to i do strany a dozadu,
- **je to skok, ne hod:** ve vzduchu se dá trochu řídit jako každý skok a nahoře se dá chytit hrany,
- **cena:** cooldown vzduchu a útočné GCD, a letíš po čitelné dráze — tam tě najde blesk,
- tělo hýbe vlastní počítač hráče hned při odeslání (žádné čekání na síť), ostatní vidí poryv u nohou.
  Boti neskáčou.

**Otevřené:** vlastní vzdušná plocha tě pořád vyhodí na 4 m. Jestli ji skok nahradí, rozhodne David.

## Tři triky s runou (od 24. 12., na zkoušku)

Tři nové způsoby, jak soupeře přechytračit. Všechny stojí na tom, co už ve hře je: runa je vidět, dá se zrušit
a dá se přerušit. Každý má protihru. **Čísla jsou první odhad** — žádný člověk je zatím nezkusil; všechna jsou na jednom
místě v `SpellTiers.cs`.

### Runa visící ve vzduchu

**Zahozená (pravým tlačítkem) nebo soupeřem vyražená runa zůstane 4 s viset tam, kde se kreslila, a dokreslit ji
může kdokoli.** Přerušíš soupeře a sešleš jeho kouzlo — nebo necháš runu viset jako návnadu a čekáš, kdo pro ni přijde.

- **jak ji dokreslit:** přijít na **7 m**, zamířit na ni (rozsvítí se zlatě, pod zaměřovačem je „LMB finish the rune“ a názvy
  kouzel, která z ní můžou být) a držet levé. Pero začíná na jejím volném konci (kroužek). Dál je to runa jako každá jiná:
  nad hlavou ji vidí všichni, vzduch ji vyrazí, tier dostane **celá** — staré čáry i nové,
- **vždycky zbývá něco dokreslit:** když už to celá runa byla, poslední čára odpadne. Z „<“ (oheň) zůstane jedna čára, a ta může být
  oheň i blesk; z jedné svislé čáry jde led, vzduch, bariéra i země,
- **aspoň jedna nová čára:** jinak (cuknutí, zrušení, menu nebo šplhání) se runa vrátí, kde visela, a zbývá jí, co by jí zbývalo,
- **visí nad hlavou autora** (střed 3,4 m nad zemí, pod stropem níž), takže se na ni musí podívat nahoru a **autor od ní musí o 2 m
  poodejít**. Schválně: nikdo tak omylem nenaváže na starou runu, když chtěl začít novou,
- **cizí runa nečeká na tvůj cooldown prvku** (ani při tvoření, ani při odeslání); zámek školy a GCD platí. Vlastní runa se řídí vším
  jako vždycky — po přerušení je tvůj prvek 3,5 s zamčený, takže soupeř má náskok a tobě na ni zbude půl vteřiny,
- **protihra:** vidí ji všichni a z každé dálky, a **jakékoli kouzlo, které jí proletí** (do 0,55 m od středu), ji rozbije a letí dál,
- jedna na hráče (nová vezme starou), kdo dřív přijde, ten ji má — rozhoduje server. Smrt autora jí nevadí,
- **nevisí** po cuknutí, po FIZZLE a po menu, a rozsype se v **šokovém poli** a od **vlastní země III**.

### Stejný prvek v ruce tě kryje

**Trefí tě střela toho prvku, který držíš v ruce: zmizí obě** („ABSORBED“). Žádné poškození, hoření, zpomalení, odhoz, výbuch,
skok blesku, ohrada ani plocha — a máš prázdnou ruku. Na tierech nezáleží (I pohltí III i naopak), voda je pořád led.

- jen **přímý zásah do těla**: výbuch vedle, otřes země, plochy, čáry, vlna ani ledová stěna ne,
- cooldown to nestojí — kouzlo jsi neposlal,
- dvě střely najednou: jednu pohltí, druhá zasáhne,
- **protihra:** co držíš, svítí nad tebou (do 18 m) — hodit něco jiného. Bariéra v ruce nekryje nic (nikdo ji nehází).

### Vylákané přerušení

**Zahodíš rozkreslenou runu a do 0,8 s tě trefí soupeřův vzduch (nebo země III): „BAITED“ a máš pevné ruce.** Runu, kterou
začneš do 4 s, ti žádné kouzlo nepřeruší — vzduch, země III ani šokové pole.

- **jednou** a jen na tu jednu runu; cuknutí ji nespotřebuje, zahození ano,
- odhoz zůstává, nebere se jen runa z ruky,
- za jedno zahození jedna odměna; vlastní země ani šokové pole se nepočítají (nikdo na tebe nic nevyplýtval),
- když už zase kreslíš a vzduch doletí až teď, přeruší tě normálně — kdo nepočkal, nevylákal,
- **protihra:** kolem rukou je **zlatá záře** a runa nad hlavou je zlatá, vidí to všichni i přes půl arény. Počkat 4 s, nebo hodit něco jiného než vzduch.

Runa zahozená jako návnada na vzduch zůstane viset jako každá jiná, takže oba triky jdou udělat naráz.

**Boti** (podle dovednosti): prvek, který cíl drží, nehodí (a když ho už mají v ruce, zahodí ho); když při kreslení vidí
letět vzduch, runu pustí a nechají ho přijít naprázdno; na pevné ruce vzduchem nehází; cizí runu si všimnou do 14 m a když ji
stihnou, dojdou ji dokreslit. Schválně do visících run nestřílejí a sami návnadu nenastražují. Vylákat přerušení stihnou jen
z dálky: ze 14 m bot na 100 % v 13 případech z 16, v běžném boji zblízka skoro nikdy — vzduch je u nich dřív, než zareagují.

**Jak je to ověřené (24. 12.):** `Audit Spells` má pro tyhle tři triky 317 situací (všechny prvky a tiery, stěny, bariéry, voda,
dvě střely naráz, smrt, menu, šplhání, cooldowny, boti na 0 a 100 %). `NetRunesAudit` je 20 situací po
skutečné síti: hostí editor, druhý hráč je web v prohlížeči s vlastní myší, odezva kolem 50 ms. Souboje botů na dvou mapách
(6 botů, 60 %, 3 min) před a po:

| | Sanctum před | po | Ruins před | po |
|---|---|---|---|---|
| zásahy | 31 % | 26 % | 24 % | 30 % |
| smrti za minutu | 5,0 | 4,0 | 5,0 | 5,3 |
| od prvního zranění do smrti (medián) | 32 s | 44 s | 34 s | 20 s |
| čas v boji | 39 % | 41 % | 38 % | 38 % |
| pohlcené střely / visící runy / dokreslené | — | 4 / 8 / 4 | — | 11 / 6 / 3 |

Na jedné mapě se boje prodloužily, na druhé zkrátily. Je to jeden běh na mapu, takže rozdíly jsou nejspíš jen kolísání; jasný posun
tempa ani jedním směrem vidět není.

## Voda a mokrý (WET)

**Led, který proletí ohnivou čárou, z ní vyletí jako voda** — kohokoli led, kteroukoli čárou, takže to
může schytat i autor. Voda:

- dá **zásah ledu bez zpomalení** a zasažený je **mokrý 4 s** (modrý nádech a kape z něj, nad ním „WET“),
- z tieru II nechá na zemi **vodní plochu** (vede blesk),
- **blesk do mokrého = 2× poškození** („SHOCK x2“) a vysuší ho,
- **oheň do mokrého jen zasyčí** („STEAM“): nehoří, a je suchý — jediná výhoda mokra,
- **mokrý na ledové ploše přimrzne** („FROZEN“) na **1,5 s** — ať na ni vstoupí, nebo mu ji někdo dá pod
  nohy. Nehne se ani neskočí, kreslit může; voda zmrzla, takže je pak suchý. Kombo: led přes ohnivou čáru,
  pak led na zem.

Ověřeno (15. 10.): led tieru II přes čáru tieru III → voda, 12 poškození, mokrý; blesk 24 (místo 12), suchý;
další blesk 12; oheň na mokrého → bez hoření, suchý; bot stojící v čáře hoří. Suchý bot na ledové ploše
nepřimrzne; mokrému ji položenou pod nohy přimrzne (rychlost 0), mokrý přestane být a po 1,5 s se zase
hýbe. Voda po stěně tieru II rozbité ohněm: 1,7 m podél stěny, 0,9 m napříč.

Zvuk čáry (15. 10.): smyčka ohně je nahlas celou dobu (RMS 0,27), tak praská jen na 0,2 (dřív 0,6) a „vuuf“
zapálení je na 0,35 (dřív 0,7); hořící člověk 0,4 (dřív 0,6).

Ověřeno měřením (dřívější čísla): odraz vyšel zrcadlově na desetinu s poškozením 17,6, vzdušný proud
vyhodil rychlostí 9,4 m/s a výbuch u stěny
odhodil hráče směrem od ní.

## Země (od 19. 10.)

**Runa Thurisaz** (trn): stonek shora dolů, v půlce dlouhý trn doprava a zpátky, dolů ke kořeni — jeden tah. Žádná
jiná runa nemá čtyři čáry „dolů, šikmo doprava dolů, šikmo doleva dolů, dolů“, rozpoznávač ji mezi
ostatními neplete. Od 23. 12. je trn delší a u stonku užší (1,35 × 0,6 místo 0,95 × 0,9): konce stonku tím narostly
a runa vychází jako ostatní (viz Kvalita tahu). Cvičný cíl `F8`.

**Kámen hozený obloukem přes kryt** — chybělo kouzlo na někoho zalezlého za zdí, oheň to uměl jen
odrazem kolem rohu. Hází se o **40° výš**, než je přímka k cíli, a takovou rychlostí, aby dopadl
**přesně tam, kam míří crosshair** (změřeno: do 0,1–0,3 m na 4–18 m). Míříš-li do nebe, spadne 24 m
před tebe. Let trvá: 4 m 0,6 s, 8 m 0,8 s, 12 m 1 s, 18 m 1,3 s; nahoře je kámen 1,5–5,5 m nad zemí. Co
mu stojí v cestě (sloup, střecha), to trefí.

**Od hodu je vidět, kam spadne** — oranžový kruh na zemi (dosah otřesu) a druhý, který se k němu stahuje,
jak kámen padá; v poslední třetině bliká. Vidí ho **všichni**, ve hře s lidmi taky: země je pomalá a
čitelná schválně, dá se jí utéct. Asistent míření ji neohýbá (dopadá, kam byla hozená). Updraft ji
odkloní nahoru jako každou střelu.

**Otřes kolem dopadu** — na zem, do zdi, do bariéry, do ledové stěny i do člověka. Kdo je do **2 m**
(tier III **2,8 m**), dostane **až 55 % zásahu** (u kraje 40 % z toho), kdo byl trefen
přímo, dostane jen přímý zásah. Vzdálenost se měří k tělu (hitbox z kostí). **Kryt kryje jen celého:**
stačí, aby k místu dopadu byla volně vidět nejbližší část těla, hrudník **nebo hlava** — hlava nad krytem
to schytá (19. 10.: kámen na hraně krytu vedle hlavy dřív nedal nic, čára ke středu těla vedla zdí;
stejně se teď počítá splash ohně a ledu tieru I). Každého v otřesu to **vyhodí** (3,5 m/s nahoru,
2,5 m/s od středu) — na chvilku ztratí krok a nemůže zatáčet. **I autora.** Spoluhráče ne. Kamera se otřese.

**Jeden kruh pro všechno:** oranžový kruh dopadu, efekt otřesu, dosah poškození i ohrada jsou stejně velké
(19. 10.: plocha měla 2,2 m a otřes 1,8/2,4 m, na tieru III vypadaly ostny menší než kruh). Efekt otřesu
je nastavený podle změřené rázové vlny (2,66 m při 1:1).

Změřeno (figurína, tier II, glyf 0,7×, ještě s 1,8 m): přímý zásah 22,4; dopad 1 m vedle 9,1; 1,3 m vedle
7,5. Autor 1 m od dopadu tieru III: 10,4, vyhozen, 0,5 s na místě. Figurína za krytem 1,6 m (hlava těsně
nad ním): kámen na horní hraně krytu 8,9 (dřív 0); do přední stěny krytu nic — je za ním celá.

**Tier II: kamenná ohrada** (od 19. 10., místo ostnů, které bodaly 2,5/s a zpomalovaly — další plocha „za
sekundu“). Po okraji otřesu vyroste kruh kamenných bodců, ~1 m vysoký, na 6 s. **Nedá se jím projít** ven ani
dovnitř — jen přeskočit (rozběhnutý skok 1,35 m ho přeskočí), při kreslení se skákat nedá. **Zastaví kouzla
letící nízko** (do ~1,1 m); vršek ohrady je pro kouzla zeď, ne zem, takže na ní nic nezůstane ležet. Uvnitř
se nic neděje. Kdo stojí přesně na čáře, kde vyroste, posune se na tu stranu, na které stál víc. Na kraji
plošiny jde po hraně (zábradlí), u zdi po její patě. Bodce jsou z balíku (stejné jako u ledové stěny)
v hnědém kamenném materiálu; efekt plochy pod nimi má jen prach a kamínky.

Ověřeno: z prostředku ohrady (1,6 m) se dojde na 1,04 m od středu, zvenku na 2,16 m — dál ne; led letící ve
0,5 a 0,9 m se o ni zastavil, v 1,3 m přeletěl; hráč 1,55 m od středu se při vyrůstání posunul dovnitř na 1,0 m.

**Jen na zemi:** na kámen, vršek zdi, krytu nebo sloupu se ohrada nepostaví (otřes ano). Zem je
terén vždy, cokoli jiného jen když aspoň 60 % kruhu o poloměru aspoň 2 m má pod sebou podlahu. Ve Valley
to splní 1 vršek kamene ze 45 a všechen terén; v Temple podlaha ano, vršek krytu (0,31) ne.
**Ohrada vznikne tam, kde kámen dopadne na zem** — ne při přímém zásahu (do tieru II). Kámen padá shora,
takže mířený někomu pod nohy ho cestou dolů trefí do těla a je to přímý zásah: na tieru II je to volba —
trefit ho kvůli poškození, nebo hodit vedle něj (do dosahu otřesu) a zavřít ho.

**Tier III:** otřes 2,8 m a každého v něm **srazí na 0,5 s** (nehne se) a **přeruší kreslení** (se zámkem
školy, jako vzduch) — tier III má mít váhu. A **přímý zásah postaví ohradu kolem nohou zasaženého** (jako
blesk III dá plochu pod zasaženého): zásah ho rovnou zavře. Jen když má pod sebou do 3 m podlahu (ne ve
skoku z římsy) a ta je zem (stejné pravidlo jako u dopadu).

**Kombinace** (od II): do ohně **magma** (pálí 1,6× víc, 7 s), do vody **bahno** (45 %, 8 s), led a
elektrickou plochu **rozbije** a postaví kolem ní ohradu — země uzemní blesk. Ověřeno: oheň 3/s → magma
4,8/s na 7 s; voda → bahno, hráč v něm na 0,45; led → ohrada.

Efekty: kámen, dopad a kruh v rukou z balíku magických útoků (Earth), otřes z AoE balíku (Earth Burst,
hraje se od rány, zvuk oříznutý na 0,47 s — změřený vrchol 0,50 s), prach plochy z jeho Earth Area, magma
z Magma Area, bahno je vodní plocha přebarvená do tmavě hnědé.

**Boti** zemi házejí hlavně na toho, kdo stojí (za krytem, při kreslení), z 4–22 m, na nohy s předstihem o
dobu letu; jejich chyba roste se vzdáleností a s tím, jak rychle se cíl hýbe.

**Další fáze (nápad, zatím ne):** kamenné bodce od nohou — vlna bodců po zemi.

---

## Kvalita tahu

Jsou to **dvě nezávislé branky** a snadno se pletou.

**Vzdálenost tvaru** rozhoduje, jestli to vůbec vyjde. Měří se v jednotkách, kde 1,0 znamená „tah s
roztřesením, na které je to nakalibrované" — takže je to číslo nezávislé na tom, který tvar kreslíš.

**Preciznost** rozhoduje o tieru (viz Tiery) a o ničem jiném. Odměna za dobré kreslení je to, co kouzlo na vyšším
tieru navíc udělá. Velikost tahu nerozhoduje o ničem; čte se
celý, i když vyjede z obrazovky (jen jeho čára se zastaví na okraji).

**Rozpoznávač čte runu po čarách.** Tah se zjednoduší na rohy a čáry mezi nimi se porovnají **úhlem**
s čarami každé runy. Nezáleží, odkud začneš (každá runa se zkouší z obou konců), zrcadlená runa je ale
pořád jiná runa. Roh je skutečná změna směru (aspoň 36°): mírný ohyb je pořád jedna čára, zakulacený
roh se počítá jako jeden roh, cuknutí na začátku nebo na konci se zahodí. Čára víc než **35°** od své
čáry v runě = jiná čára, kouzlo nevyjde.

**Tier** počítá z toho, jak přesně úhly seděly (nejvíc), jak rovné čáry byly a jak odpovídá poměr jejich
délek. Hotové čáry se hned kreslí **narovnané** — ve stopě i v runě nad hlavou, kterou vidí soupeř.

Změřeno na stovkách strojově „ručně“ kreslených run (`Tools/Arena/Rune Recognition Bench`): pečlivě
100 %, průměrně 97–100 %, odfláknutě 72–92 % (zbytek většinou fizzle). Nejhůř Thurisaz (země): 97 a 72 %; s krátkým
trnem do 23. 12. to bylo 71 a 42 %. Kolečka nevyjdou nikdy, náhodné klikyháky v 9 %. Perfect dá jen pečlivá kresba.

Původní $P (mračno bodů) zůstává v tréninku na `F7` pro porovnání.

---


## Hra ve více lidech

**Menu:** jméno, *Training*, *Host a game*, *Find a game* (seznam otevřených her), *Join* s kódem. Trénink je ta samá hra, jen bez soupeře —
všechno jde stejnou cestou jako online, takže co funguje v tréninku, funguje i ve dvou.

**Připojení kódem.** Hostitel klikne *Host a game* a otevře se **lobby** s kódem místnosti (Copy code,
na webu i Copy invite link). Kdo kód zadá v menu, objeví se v lobby. Jde to přes Unity Relay, takže nikdo
nemusí otevírat porty ani znát cizí IP. Když hostitel odejde (*Close room*), hra končí i pro ostatní.
V místnosti je nejvýš 6 hráčů včetně botů (mapy mají 6 spawnů, 3 na stranu); přijde-li člověk do plné
místnosti, jeden bot mu uvolní místo.

**Seznam otevřených her** (od 23. 10., `PublicRoom` a `RoomBrowser`, služba Unity Lobby):
- **Hostitel.** Hra se po *Host a game* sama zapíše do seznamu. Pod *Host a game* je přepínač: *open*
  (kdokoli ji najde) nebo *private* (jen s kódem jako dřív). V lobby hostitel vidí, jestli je hra v seznamu.
- **Kdo hledá.** *Find a game* ukáže hostitele, mapu, režim, jestli se čeká v lobby nebo hraje, kolik je
  lidí ze 6 a kolik botů. *Join* je totéž, jako zadat kód. Bez jména se seznam zavře, kód se vyplní a
  bliká pole na jméno. Plná hra má místo *Join* nápis *Full*. Hra z jiného buildu má poznámku *other
  version*, připojit jde, ale nemusí to projít.
- **Udržování.** Hostitel je jediný, kdo do záznamu píše. Každé 2 s pošle změny (mapa, režim, počet lidí,
  zápas) a každých 12 s se ozve, že žije. Po *Close room* nebo odchodu záznam smaže. Když hostitel prostě
  zavře záložku a smazat nestihne, služba ho přestane ukazovat sama: změřeno 23. 10., zmizel do minuty.
- **Cena.** Unity Lobby je zdarma do 10 GiB přenosu měsíčně. Záznam má pár set bajtů, takže je to
  prakticky zadarmo. Relay je zdarma do průměrně 50 hráčů online za měsíc.
- **Ověřeno.** Hostitel v editoru, web ve druhém okně: hra v seznamu, připojení ze seznamu, počet 2/6
  se propsal, po zavření místnosti seznam prázdný a host se vrátil do menu se zprávou.

**Server na vlastním PC** (od 23. 10., `NetSession.Mode.Server`, `Tools/Arena/Build Server`):
- **Co to je.** Ta samá hra spuštěná bez okna a bez vlastního hráče (`-batchmode -nographics -server`). Drží
  jednu místnost, která je vždy ve *Find a game* pod jménem z `-room` (výchozí „Mage Cast server“).
  Připojuje se k ní stejně jako ke hře hráče: ze seznamu nebo kódem. Spojení jde přes Relay, takže se nic
  nenastavuje na routeru a funguje i web.
- **Kdo velí** (`Lobby.Leader`). V místnosti hráče velí hostitel (štítek HOST). Na serveru velí první, kdo
  přijde (štítek LEADER). Když odejde, vedení převezme další. Vedoucí vybírá mapu, režim a killy, přidává
  boty a spouští zápas. Jeho kliknutí jdou na server zprávou a server je provede, jen když přišly od
  vedoucího. V Esc menu má vedoucí *Back to the lobby* a místo *Close room* jen *Leave*.
- **Když všichni odejdou**, i uprostřed zápasu: server se vrátí do lobby, odebere boty, nastaví *Free for
  all* do 5 a čeká na dalšího.
- **Výpadek:** když server ztratí spojení s Relay, za 10 s založí novou místnost s novým kódem. Když spadne
  celý, `start-server.bat` ho za 10 s pustí znovu.
- **Běží na 60 snímků/s** (`Application.targetFrameRate`), aby zbytečně netočil jádrem. Post-processing
  se bez okna nezapíná. Zásahy počítá podle kostí, které se animují i bez kamery (`AlwaysAnimate`).
- **Stavba a spuštění:**
  1. *Tools/Arena/Build Server* postaví `Builds/Server/MageCastServer.exe` a vedle něj `start-server.bat`
     a `stop-server.bat`. Staví se hned po webu ze stejného kódu, protože si bere razítko posledního web
     buildu. Jinak by ho seznam ukazoval jako *other version*.
  2. Pustí se dvojklikem na `start-server.bat`. Jméno místnosti je v souboru na řádku `set ROOM=`.
  3. Co server dělá, jde do `server.log`; předchozí běh zůstane v `server-previous.log`.
  4. Zastavuje se `stop-server.bat`.
- **Ověřeno v editoru** (server bez hráče, dva weboví hráči):
  - server je v seznamu jako 0/6;
  - první hráč je LEADER: přidal bota, změnil mapu, spustil zápas na serveru a vrátil všechny do lobby;
  - druhý hráč viděl „the leader chooses“ a po odchodu prvního se stal vedoucím;
  - po odchodu obou byla místnost prázdná, bez botů a dál v seznamu.
- **Ověřeno naostro** (`start-server.bat`, server bez okna):
  - naběhl za pár sekund a zapsal se do seznamu jako „Mage Cast server“ bez poznámky *other version*;
  - web se připojil, přidal dva boty a odehrál zápas: boti útočí, zabíjejí se a skóre se počítá;
  - po odchodu hráče se místnost vyprázdnila;
  - `stop-server.bat` zastavil server i spouštěcí smyčku;
  - v logu žádná výjimka.
- **Nároky** (PC s 20 vlákny): prázdný server 133 MB paměti a 5 % jednoho jádra; zápas s hráčem a dvěma
  boty 202 MB a asi třetina jednoho jádra.
- **Pozor:** server se spouští plnou cestou (`"%~dp0MageCastServer.exe"`). Windows jde nastavit tak, aby
  programy z aktuální složky jménem nespouštěl (`NoDefaultCurrentDirectoryInExePath`), a pak server hned
  skončil, aniž by zapsal log.

**Lobby** (scéna `Lobby`, kreslí ji `LobbyScreen`, stav drží síťový objekt `Lobby`):
- **hostitel = leader.** Jen on vybírá **mapu** (karty s náhledem), **režim** (*Free for all* / *Teams*) a
  **počet killů k výhře** (5 / 10 / 15 / 20; režim nastaví výchozí 5, resp. 10), přidává a odebírá boty
  (v týmech přímo do týmu, bota přesune tlačítkem „to Red/Blue“) a nastavuje jejich dovednost.
- **ostatní** si v týmovém režimu vyberou tým (*Join Blue / Join Red*, max 3 na tým) a dají **I'M READY**.
  Změna týmu ready zruší. Když hostitel změní mapu, režim nebo počet killů, ready se zruší všem — nikdo
  nespustí zápas na mapě, se kterou ostatní nesouhlasili (ukáže se jim upozornění).
- **START MATCH** jde, až jsou ready všichni lidé (boti jsou ready vždy), jsou aspoň 2 hráči a v týmech má
  každý tým aspoň jednoho. Na tlačítku je vidět, na co se čeká.
- Lobby objekt není vázaný na scénu, takže jde se všemi do arény a zpátky. Kdo se připojí během zápasu,
  dostane tým (ten menší) a naskočí rovnou do arény.

**Co vidí soupeř:**
- **runu, jak ji kreslíš** — bíle nad tvou hlavou, tak jak ji kreslíš ty (ne zrcadlově). Jakmile ji
  pustíš a kouzlo držíš, zbarví se barvou kouzla. Tohle je druhá polovina hlavního pravidla: kreslení tě
  vystavuje, a soupeř to musí *vidět*, aby na to mohl reagovat,
- **název kouzla ve chvíli, kdy vznikne** — když dokreslíš a kouzlo držíš, ne až když ho vypustíš. Od té
  chvíle soupeř ví, co na něj čeká. Kritický zásah má vykřičník. Taky FIZZLE, INTERRUPTED a DROPPED,
- **poškození** jako číslo nad zasaženým. Hoření se sčítá do jednoho rostoucího čísla, ne čtyři za
  sekundu,
- tvoje jméno, životy a to, kam se díváš.

**Kdo o čem rozhoduje:**

| co | rozhoduje | proč |
|---|---|---|
| pohyb, míření, kreslení | každý sám za sebe | jinak by každý krok čekal na odezvu |
| jestli kouzlo trefilo, poškození | hostitel, jednou | zásah se počítá právě jednou |
| odhození, zpomalení, vyhození | tvůj počítač, na pokyn hostitele | tělo je tvoje |

Každý vidí svou kopii každého kouzla (letí, odráží se, bliká stejně), ale ubírá jen ta hostitelova.
Plocha na zemi je jedna — pošle ji hostitel všem.

**Smrt:** na nule padneš (animace pádu podle směru, odkud nejspíš přišla rána) a tělo leží bez kolize
až do respawnu. Za 3 s jsi zpátky na spawnu, který žádný živý soupeř nevidí, a z takových co nejdál od
ostatních. Vlastní oheň nebo vlastní výboj v ledu tě zabít může, ale soupeři to nepřipíše. Jméno
soupeře nad hlavou vidíš, jen když ho vidíš (ne přes zeď).

**Skóre a zabití na obrazovce** (od 22. 10., `Scoreboard`, `KillFeed`):
- **nahoře uprostřed** pruh hráčů od nejlepšího: pořadí, jméno, zabití / smrti, ty zlatě (víc než pět
  hráčů: první čtyři a ty); v týmové hře skóre obou týmů na deskách v jejich barvách,
- **Tab (drž)** celá tabulka: hráč, zabití, smrti, K/D (s nulou smrtí K/D = zabití), boti se štítkem BOT,
  mrtví DOWN; v týmové hře každý tým pod svým skóre. Tabulka je i v Esc menu (vedle, kde je místo) a pod
  výsledkem na konci zápasu,
- **vpravo nahoře** kdo koho zabil a čím: zabiják, runa kouzla v barvě prvku (u hoření, magmatu a nárazu
  do zdi navíc BURN / MAGMA / SLAM), oběť; tvoje zabití se zlatým okrajem, tvoje smrt s červeným. Server
  posílá příčinu s každým zabitím (`Health.LastCause`); bez útočníka a příčiny „went down“. Každý řádek
  vydrží 6 s. Patří sem i panáci v tréninku („David ᚲ Dummy“), jinak by tam, kde se hra zkouší nejdřív,
  nebylo vidět nic.
- Nápis s tréninkovými klávesami (PRACTICE F1–F8) z obrazovky zmizel; klávesy pro záznam fungují dál.

**Zápas:** první na nastavený počet zabití (výchozí 5) vyhrává. Všem se ukáže vítěz a skóre, 6 s se
nikdo nehýbe, pak se všichni vrátí do lobby (bez lobby — jen když se aréna pustí přímo — se skóre vynuluje
a začne nový zápas). Hostitel může zápas ukončit dřív v Esc menu: *Back to the lobby*. V tréninku zápasy nejsou.

**Týmy** (režim *Teams*, Modří proti Červeným, max 3 na tým): počítají se killy celého týmu (výchozí 10),
nahoře je skóre obou týmů na deskách v jejich barvách. Modří začínají na spawnech A, Červení na B; respawn je na
spawnu vlastní strany, který žádný soupeř nevidí (jen když hlídá všechny tři, kdekoli). Pravidlo mezi
spoluhráči je jedno: **kouzlo spoluhráče ti nikdy neublíží ani tě neodstrčí**. Střely spoluhráčem proletí
(nezastaví se o něj, nezpomalí ho, neshodí mu runu), jeho oheň, výbuch, splash ani výboj ho nezraní, jeho
šokové pole mu nebere runu, vzduch ho neodhodí, bomba ho nevtáhne, blesk na něj nepřeskočí. Co je jen
zem, zůstává zemí: led spoluhráče klouže i tobě a **updraft spoluhráče tě vyhodí vysoko jako jeho samotného**
(výtah pro tým). Vlastní kouzla ubližují i tobě jako dřív. Jména spoluhráčů (v barvě týmu) jsou vidět i přes
zdi, soupeřů jen na přímý pohled. Boti útočí jen na soupeře.

**Boti:** v online hře je přidává hostitel v lobby (do týmu), v tréninku v Esc menu (*Add bot*,
*Remove bots*, dovednost 0–100 %, volba „boti mě nechají být“ pro sledování jejich souboje). Bot hraje stejným tělem a
podle stejných pravidel jako člověk: kreslí runu (trvá podle počtu čar, zpomalí ho, runa se mu kreslí nad
hlavou, vzduch mu ji shodí), runa mu může nevyjít nebo vyjít na nižším tieru, platí pro něj cooldowny, GCD,
zámek školy i NOT READY, chodí po mapě po spočítané síti (po schodech a rampách, na hrany nešplhá).

**Ví jen to, co by věděl člověk** (od 13. 10.; předtím viděl přes zdi, za sebe a reagoval v tom samém
snímku):
- **oči:** vidí asi 110° před sebe (jako kamera za zády) a kohokoli do 3,5 m; přes zeď nevidí. Když se
  prochází, rozhlíží se do stran,
- **paměť:** kde někoho naposledy viděl, si pamatuje 7 s — dojde tam, rozhlédne se, a když nikdo není,
  zapomene,
- **zásah:** ví, kdo ho trefil a odkud (jako ty podle směru střely), a otočí se tam,
- **reakce:** všechno vidí se zpožděním 0,6–0,15 s (podle dovednosti), takže předsazení míří tam, kam
  jsi *šel* — změna směru ho nechá minout. Chyba mušky roste se vzdáleností a s tím, jak rychle mu
  přebíháš před očima,
- **otáčení:** jen rychlostí ruky na myši (380–760 °/s) a kouzlo pošle, až má cíl před sebou.

**Dovednost (posuvník 0–100 %):** ovlivňuje mušku, předsazení, reakci (0,6–0,15 s), otáčení, rychlost a
jistotu kreslení (na 0 % fizzlne čtvrtina run a kreslí skoro o půl sekundy déle), tier run, pauzy mezi
kouzly, úhyby, jestli v boji stojí na místě a jestli vidí chytré kouzlo (blesk do ledu, vzduch na kreslícího).

**Od 20. 10. je to znát po celé délce posuvníku.** Dřív se většina projevila až úplně dole: boti proti sobě
trefovali na 20 % 40 % střel, na 60 % 43–50 %, na 100 % 50 % — a 60% bot kreslil tier III každou pátou runu.
Teď roste muška, předsazení i kvalita run se sliderem rovnoměrně:

- **muška:** chyba napříč směrem střely (do strany a nahoru/dolů — dřív i podél střely, kde nic neměnila)
  0,25 m × (1 − dovednost) na jakoukoli vzdálenost + (0,02 + 0,2 × (1 − dovednost)) m na metr + podle
  toho, jak rychle cíl přebíhá: na 7 m je to ±0,14 m na 100 %, ±0,8 m na 60 %, ±1,5 m na 20 %,
- **předsazení:** 100 % předsadí celé, 0 % jen ze 40 %,
- **tier runy:**

| dovednost | fizzle | I | II | III |
|---|---|---|---|---|
| 0 % | 25 % | 50 % | 24 % | 0 % |
| 20 % | 18 % | 44 % | 38 % | 0 % |
| 40 % | 12 % | 36 % | 51 % | 2 % |
| 60 % | 8 % | 29 % | 58 % | 5 % (dřív 19 %) |
| 80 % | 5 % | 23 % | 60 % | 13 % |
| 100 % | 4 % | 16 % | 55 % | 25 % |

Naměřeno (6 botů proti sobě, ~100 s, Temple): zásahy **24 % na 20 %, 33 % na 60 %, 53 % na 100 %**
(dřív 40 / 43–50 / 50 %). Starší měření proti hráči, který jen uhýbá (před touto změnou): 0 % ~15–30
poškození za minutu, 50 % ~77, 100 % ~150.

**Chová se jako člověk:** nejdřív odpovídá tomu, kdo na něj střílí; po spatření soupeře chvíli počká, než
začne kreslit; střele, kterou vidí letět na sebe, uhne úkrokem, když to stihne (ne vždy, podle dovednosti);
těžce zraněný bez bariéry se na pár sekund schová z dohledu a pak se vrátí. Vybírá kouzlo podle situace:
blesk na soupeře na ledu nebo ve vodě, vzduch na blízko nebo na toho, kdo kreslí, bariéru, když je zraněný
nebo pod palbou, jinak oheň a led. Zabití se jim připisují (každý má vlastní číslo útočníka). Jejich zásahy
se počítají v přesnosti zvlášť, jako „(bots)“.

**Mapy:** v online hře vybírá hostitel v lobby, pro trénink se vybírá v menu — *Sanctum* (první aréna,
scéna Arena_Blockout; do 21. 10. šedý „Blockout“), *Temple*, *Crossing* a *Valley*. Náhledy map v lobby generuje
`Tools/Arena/Build Map Previews` (po změně mapy pustit znovu).

**Blockout jako Svatyně run** (od 21. 10.; `Tools/Arena/Rebuild Blockout` postaví rozložení a
`ArenaSanctum` ho obleče). Rozložení se nezměnilo — kvádry jsou pořád hra, kryt po prsa 1,6 m, plošiny
1,2 m, audit krytu PASS. Vzhled ve stylu kouzel z balíků: kamenné nádvoří plující v soumraku.
- **kámen:** vlastní shader `SanctumStone` — dlaždice a cihly promítané ze světa (jako `WorldStone`) plus
  ručně „malované“ světlejší ošoupané hrany, velké skvrny druhé barvy a tmavší pata. Hrany se počítají
  z kvádru samotného, proto tyhle objekty nejsou ve statickém batchingu.
- **zdi:** římsa a cimbuří proti obloze, pilastry, prapory v barvách prvků se zlatými proužky,
  krystalové lucerny,
- **jádro:** podstavec, opěrné pilíře, svítící pásy a kruhy; nahoře **léčivý pramen** pod **plovoucím krystalem**,
- **pilíře:** každý v barvě jednoho prvku, svítící hrany, s ohněm v míse nahoře,
- **zem:** dvojitý svítící prstenec kolem jádra.
- **Symboly run v mapách nejsou** (od 22. 10., na přání): zmizely ze zdí, pilířů, desek, podlahy,
  praporů, oltáře a obelisku ve všech mapách. Svítící čáry a kruhy zůstaly.
- **kolem:** plovoucí skalní ostrovy, malovaná soumraková obloha (`SanctumSky`: fialová, růžová, jantarový
  obzor, slunce, pásy mraků, hvězdy), poletující světélka.
- **Světlo:** teplé nízké slunce s tvrdšími stíny, tmavší okolní světlo. Odrazy oblohy jsou na třetině —
  bledá obloha zrcadlená ve všem pod šikmým úhlem dřív vybělila celý obraz a postavy ztratily barvu.
  Okolní světlo a odraz oblohy se při přestavbě **pečou** do scény (`ArenaSanctum.BakeEnvironment`, bez
  lightmap, 1 s): editor si je dopočítává sám, ale build má jen to, co je uložené — bez toho byla ve webové
  verzi každá strana mimo slunce skoro černá. (Od 22. 10. stejně i Temple, Crossing a Valley.)

**Výkon (web):** první verze stála 1331 vykreslovacích dávek (Temple 227). Teď ~400 na webové kvalitě:
- kámen čte polohu v kvádru a jeho velikost z vlastního meshe (uv3, uv4), ne z matice objektu, takže se smí
  statický batching (dřív kvůli hranám vypnutý),
- runové čáry jedné skupiny jsou jeden mesh (dřív ~130 LineRendererů), svítí a vzplanou přes property block,
- **žádná bodová světla** — samotná zdvojnásobila cenu (každé = další průchod přes všechno v dosahu); efekty
  z balíků mají vlastní „Light" systém se světlem, ten se vypíná (`AmbientFx`), a z plošných efektů zůstávají
  jen vybrané části,
- plovoucí ostrovy se hýbou jen ty s krystalem, ostatní stojí a slučují se.

**Aktivní prvky Svatyně:**
- **Skokové plošiny** (4, 3 m od paty jádra, kruhy v barvě vzduchu): kdo na ni vstoupí, toho vyhodí vysokým obloukem
  (3 m nad vrchol) na vrchol jádra (5 m) — jediná cesta nahoru; dolů se seskočí. (Původně 1,9 m od jádra
  a 2 m nad vrchol: z bližšího okraje plošiny oblouk narazil do římsy a hráč zůstal na jejím okraji.) Vyhazuje si každý počítač svého hráče
  (boty server), jako updraft; všichni vidí runu vzplanout a slyší vzduch.
- **Léčivý pramen** na vrcholu jádra: kdo v něm stojí, dostává **5 životů/s**, ale ne do 2 s po zásahu
  (doplní mezi souboji, nepřeléčí souboj). Nahoře není žádný kryt a vidí tě celá aréna. Léčí server.
  Ověřeno: z 60 na 82,5 za 6,5 s.
- **Svítící čáry, které odpovídají kouzlům:** čáry a kruhy v pilířích, jádře a deskách dýchají klidným světlem a když
  do kamene udeří kouzlo, rozzáří se jeho barvou (oheň oranžově, led modře…) a během ~2 s se vrátí.
- **Boti** plošiny i pramen používají: zraněný bot bez soupeře na dohled dojde na nejbližší plošinu, nechá
  se vynést k prameni, a vyléčený (nebo když jde za soupeřem) z jádra seskočí.

**Dokončení obrazu ve všech arénách** (od 21. 10.; balík Post Processing v2, profil staví
`Tools/Arena/Build Post Fx`, kameře ho při načtení arény přidá `World.PostFx` — menu a lobby zůstávají bez):
- **záře (bloom):** jen to, co je jasnější než bílá — kouzla, rozsvícené runy, oheň, slunce; bledý kámen ne
  (práh 1, síla 4),
- **ACES tónování:** jasná obloha nebo ohnivá koule se zaoblí místo přepálené bílé skvrny (v záběrech s
  ohněm bylo přepálených 2–10 % obrazu, teď 0–0,3 %); střední tóny stáhne dolů, proto expozice +1 EV
  (průměrný jas záběrů zůstal ±10 %),
- lehká vinětace (0,2) a rychlé FXAA (web nemá MSAA).
- **Cena na webu:** 127 snímků/s se zapnutými, 132 s vypnutými (≈ 0,2 ms na snímek). Na webu se barevné
  ladění počítá přes 2D tabulku, protože WebGL nemá compute shadery.
- Vypínač *Glow and colour effects* v Nastavení (pro slabý počítač). Kritický zásah proto pořád čte jako
  kritický i bez záře — vlastní emisí a velikostí.
- `ArenaPostFx.Capture` vyfotí scénu s efekty a bez nich a vrátí průměrný jas a podíl přepálených pixelů.

**Vzhled ostatních map** (od 22. 10.): Temple, Crossing a Valley jsou oblečené stejnými kousky jako Svatyně —
`ArenaKit` (malovaný kámen `SanctumStone` s ošoupanými hranami, mechem a skvrnami i na vodorovných plochách,
malovaná obloha `SanctumSky` s denními mraky, runy pečené do jednoho meshe, efekty z balíků, plovoucí skály,
zapečené okolní světlo). Každá mapa má svůj soubor `Arena<Mapa>Look.cs`, stavitel ho volá sám. Nic z
oblečení nemění, jak se hraje: všechno, do čeho by hráč mohl vejít, je bez kolizí a nízké (rákos, kamínky),
pevné jsou jen pilastry u zdí; audity map dávají stejné dosažitelné plochy a stejné krytí jako předtím.
- **stromy** (`ArenaTrees`): listnaté, jehličnaté, keře, břečťan a rákos se generují jako meshe (shader
  `Foliage`: barva podle výšky v koruně, bez textury) a stojí jen **mimo** hrací plochu, aby se jimi nechodilo,
- **vzdálené hory** (`ArenaKit.Ridge`, shader `Distant`): prstenec štítů v oparu, ve Valley se sněhem.
- **Výkon na webu** (snímky/s bez omezení, CPU na snímek): Sanctum 127 / 3,1 ms, Temple 116 / 3,9 ms,
  Crossing 117 / 3,9 ms, Valley 108 / 4,6 ms. Ve Valley stojí většinu terén (bez oblečení ~546 dávek,
  s ním ~633); oblečení Temple přidává ~250 dávek, statické slučování z 1172 kreseb dělá 134.

**Ohně v mapách** (pánve, pochodně, lucerny, pilíře Svatyně) jsou od 22. 10. vlastní klidný plamen
(`ArenaKit.Flame`): ~20 slabých měkkých světel stoupá a mírně se vlní, součet svítí. Oheň z balíku je
jednorázový obláček se zábleskem, dělaný pro okamžik kouzla — udržovaný hořet v mapě blikal jako na diskotéce.
Jas záběru na plamen kolísá o ±0,7 % (šest vzorků za 12 s).

**Prosvítání ploch (z-fighting)** — od 22. 10. měří `Tools/Arena/Audit Overlaps (all maps)`: dvě plochy v
jedné rovině, otočené stejně a překrývající se, hloubkový buffer neumí seřadit a při pohybu kamery se
proplétají v pruzích. Bylo jich 70 (Sanctum), 40 (Temple), 12 (Crossing) a 56 (Valley); teď je to ve všech
mapách **0**. Typické příčiny a jak se jim teď vyhnout:
- dvě zdi, které obě vedou až do rohu → kratší z nich končí na té delší (vnější zdi, rohy věží a kaple),
- ozdoba položená naplocho na blok (hlavice, krytka, římsa) → stojí 2 cm nad ním (`ArenaKit.Proud`),
- dva pásy křížící se v rohu → `ArenaKit.Band` dělá jeden pár o 2 cm větší,
- díl ukrytý celý ve zdi (parapet „okna" v kapli Crossing — okno nikdy neexistovalo) → pryč,
- stejně vysoké sousední kusy zdi na věžích Valley → každý druhý o 2 cm vyšší, podlaha věže 2 cm pod nimi.
Audit hledá jen plochy v jedné rovině; mírně skloněná plocha protínající jinou (most v Temple, 7°) se s ní
proplétá podél průsečnice stejně — takové kusy mají končit tam, kde se potkají, ne skrz.
Kamera do zdí nevidí (sférický test 0,28 m proti kolizím, blízká rovina 0,05 m); ozdoby bez kolizí u zdí
(prapory, břečťan) stojí tak, aby kamera skončila před nimi.

**Temple** (generuje `Tools/Arena/Build Temple Map`, měří `Tools/Arena/Audit Temple`): zřícený chrám
44 × 44 m, čtvrtina orazítkovaná čtyřikrát otočením. Výšky jsou jen tyhle: 1,2 skok, 1,6 kryt po prsa
(dá se vyšplhat), 2,4 hrana na vyšplhání, 4 patro (po rampě).
- **střed:** oltář 2,4 m s obeliskem, na každé straně schody,
- **rohy:** věž o dvou podlažích — místnost se dvěma dveřmi, uvnitř rampa na střechu s cimbuřím,
- **mosty:** ze střechy každé věže dolů na roh oltáře. Výhled, ale žádný kryt — a vzduch tě z nich shodí,
- **boční uličky:** půlka je propadlina 1,2 m (kouzla létají nad tebou, plochy se v ní drží), půlka ruina
  (zeď 2,4 m na vyšplhání, padlý sloup, kryt po prsa).
- **vzhled** (`ArenaTempleLook`): pískovcový chrám v džungli ve zlaté hodince. Velké kvádry, mech na
  vrcholech; na oltáři kruhy, na obelisku zlaté pásy a špička, nad ní otáčející se krystal; od paty schodů
  vedou ke každé vnější zdi **linie síly** do velkého svítícího kruhu — zásah do zdi rozsvítí celou linii až
  k oltáři. **Mosty** končí přesně tam, kde přistávají (dřív přesahovaly o 15 cm: mírný sklon 7° protínal
  rovinu střechy věže a v pásu podél hrany se obě plochy proplétaly), a dosedají 1 cm pod střechu.
  Oheň v pánvích u věží, prapory, břečťan z říms, za zdmi koruny džungle, zalesněné kopce, sesterská
  pyramida a hory v modravém oparu. Opravená chyba geometrie: třetí zub cimbuří na věžích visel 0,6 m
  za věž a vedl skrz parapet — teď roh drží sloupek.

**Crossing** (`Tools/Arena/Build Crossing Map`, `Audit Crossing`): nádvoří 48 × 40 m s vyschlým
korytem řeky (1,2 m) napříč středem. Polovina otočená o 180° — tým B na +z, tým A na −z.
- **brod:** prostředních 6 m koryta je pevná zem se sochou,
- **mosty:** na x = ±15 ve výšce 2,4 m, pod nimi se dá projít korytem; jeden konec ústí na terasu s
  cimbuřím, druhý sestupuje po schodech,
- **břehy:** kolonáda, zřícená kaple bez střechy, ruiny brány vzadu (za nimi spawny), v korytě kameny.
- **vzhled je záměrně tlumený** (šedomodrý kámen, šedozelený mech, jen pár slabých teplých lamp), aby
  nejbarevnější věc na obrazovce byla kouzla; nic nesvítí studeně, protože tyrkysová čára vypadá jako led.
  Slunce svítí z boku, aby oba týmy měly stejné světlo.
- `ArenaCrossingLook`: nádvoří u lesa v jemném ránu; v korytě tmavé oblé kamínky a suchý rákos (světlé
  hranaté kamínky vypadaly jako kostky ledu), na brodu velká kamenná lucerna s plamenem, v lucernách na
  sloupcích malé plameny, na oltáři kaple svíčky, prapory v tlumené vínové a břidlicové bez run.

**Valley** (`Tools/Arena/Build Valley Map`, `Audit Valley`): travnaté údolí 88 × 88 m (čtyřikrát
víc plochy než Temple) obklopené horami. Terén je generovaný: mírné kopce (±2,4 m), za okrajem hory,
na úpatí neviditelná hranice. Polovina otočená o 180°, tým B na +z, tým A na −z.
- **pevnost uprostřed** a **čtyři zřícené kruhové věže**: zbytky zdí rostou po kruhu vždy o skok nebo
  vyšplhání výš, takže se po nich dá vylézt až na podlahu nahoře (4,8 m),
- **skupiny balvanů** asi 13 m od sebe (velký kámen na schování, menší na vylezení) a mezi nimi otevřená
  tráva, **zbořené zdi** a jedna u každého spawnu,
- tlumené barvy (tráva ztlumená, šedé kameny), slunce z boku, bez mlhy.
- `ArenaValleyLook`: horské údolí v jasném ránu. Malovaný terén (louka s drobnými kvítky, hlubší tráva,
  skály, vyšlapaná cesta), na svazích za hranicí jehličnatý les a níž listnáče (každý strom má dvojče
  otočené o 180°, jako všechno v této mapě), nad horami zasněžené štíty. Na podlaze pevnosti kruh run,
  nad ní krystal viditelný z celého údolí, na vysokých kamenech pochodně a prapory, po věžích břečťan.
- **Audit krytí Valley hlásil FAIL** (15 z 6951 míst přes 8 m, nejhorší 11,1 m) — už před novým vzhledem,
  ověřeno sestavením původní verze. Všech 15 míst bylo na vršku nízkého balvanu (0,8–1,2 m nad zemí):
  audit měřil krytí od výšky kamene, ale bezpečí je seskok za ten kámen — kryt byl 0,1–0,6 m od nich.
  Audit teď u nízkého vyvýšení (do 1,3 m) měří od země, na kterou se seskočí: Valley PASS (nejhůř 7,4 m),
  Temple 4,7 m, Crossing 4,8 m; dosažitelná místa beze změny.

**Jak se postava hýbe (od 23. 12.):** čísla pohybu jsou stejná, mění se jen to, co je vidět. Nohy běží tam, kam se běží, a tak rychle, jak se tělo posouvá (podklouznou o 6–23 % rychlosti, dřív o 38–152 %). Na místě chodidla stojí a otáčí se nejdřív hlava a trup; teprve od zhruba 40° se překročí. Na svahu, schodech a hraně stojí každá noha na svém, po schodech se běží po stupních a tělo stoupá plynule. Každá změna animace navazuje na polohu i rychlost, kterou tělo právě mělo. Do zdi se nohy zastaví a ruce ani chodidla jí neprojdou. Při pádu se nohy natáhnou k zemi a kolena dopad přijmou. Zásah od 5 životů výš tělem trhne ve směru rány. S kouzlem v ruce nohy klušou pomaleji (dřív jiná chůze z jiné sady), paže se nezměnily. Když se hra zasekne na jediný snímek, nohy s postavou nehodí (dřív uskočily o 50–160 cm, teď nejvýš o 5–20). U nízkého soklu, na který tělo nevyjde, zůstane chodidlo na zemi, a kdo se otočí v pádu, tomu se nohy neprohodí. Dělá to `BodyMotion` až po animátoru, na každém stroji i na serveru, protože zásahy se počítají proti kostem. Měří to `Tools/Arena/Audit Motion` (klouzání nohou, škubnutí za snímek, chodidla v zemi a nad ní), film z boku umí `MotionAudit.Film`.

**Jak vidíš ostatní hráče (od 23. 12.):** jejich pohyb se přehrává rovnoměrně podle času, kdy ho udělali, ne podle toho, kdy
zpráva dorazila. Dřív každé zavlnění sítě a každý zásek na jejich počítači pohnul tělem: v klusu 5 m/s kolísala rychlost mezi 3,4 a
6,5 m/s, u hráče s trhaným obrazem mezi 1,0 a 12,8; teď 4,9–5,1. Skok, lezení a dopad jedou ve stejné zprávě jako poloha, takže nohy
sedí s tělem (dřív uskočily až o 57 cm). Vidíš je stejně pozadu jako dřív (kolem 0,1 s za sítí); jen hráče, kterému se hra seká, až
o 0,07 s víc. Zásahy rozhoduje server jako předtím. Dělají to `OwnerNetworkTransform` a `MotionPlayback`, měří `Audit Playback`,
`MotionAudit.StartSeen` a ve skutečné hře `NetMotionAudit`.

**Boti a předměty (od 23. 12.):** bot se nezasekne o věci. Za zem bere jen to, kde se dá opravdu stát (ne vnitřek bloků
ani plochu nad hlavou), z nízké terasy seskočí, a když se 2 s neposune, ukročí stranou místo dalšího poskakování. Míří,
uhýbá a střílí stejně jako dřív.

**Pohyb:** chůze 5,0 m/s, sprint (Shift) 7,2 m/s. Rozjezd do klusu ~0,3 s, do sprintu ~0,5 s, zastavení ~0,2 s, otočka úhybu ~0,5 s (setrvačnost ~0,4 m), zatáčka o 90° ~0,3 s; změna směru je oblouk, ne zlom, aby se dal soupeř předvídat. Ve vzduchu se dá skok jen trochu ovlivnit. Měří to `Tools/Arena/Audit Movement`, chůzi po mapách `Audit Walking`. Od 23. 12.: skok je 1,35 m při jakékoli snímkové frekvenci (dřív 1,29 při 60 a 1,16 při 20 snímcích/s), hlava se nedrží stropu (dřív až 0,68 s) a z rampy nebo schodů se běží po zemi (dřív 66–95 % cesty dolů ve vzduchu, bez zatáčení a brzdění). **Z mapy se nedá ven:** vnější zdi drží tělo v jakékoli výšce, kouzla přes ně létají dál; kdo by se přesto dostal pod svět, padne („went down“) a vrátí se na spawn. Sprint stojí staminu (žlutý pruh nad životy):
plná vydrží 4 s sprintu, doplní se za 3,5 s od chvíle, kdy přestaneš (s pauzou 0,8 s). Když ji
vyčerpáš, sprintovat jde znovu až od 30 %. Skok z běhu vpřed (i bez Shiftu) má animaci skoku z běhu. Tvrdý dopad (pád z ~3 m a víc) v pohybu je
kotoul.

**Schody:** tělo vyjde schod naráz, ale obraz i postava na něm doplynou asi za pětinu vteřiny (od 23. 12.; dřív kamera
na každém schodu cukla). Jen na schodech a jen na tvé obrazovce: skok, vyhození, šplhání ani rampa se nezpožďují a server o tom neví.

**Šplhání:** skoč proti hraně a drž směr k ní. Na cokoli, co má vršek do 1,3 m nad tvýma nohama ve
skoku (tj. hrany do ~2,6 m), se vytáhneš za 0,7 s (ruce na hraně, podřep, vstaneš). Během šplhání nekreslíš ani neposíláš (kouzlo v
ruce zůstává) a přímý zásah tě pustí dolů. Na 2,8 m zeď ani na 4 m patro se vyšplhat nedá.

---

## Rozhodnuté, ale nepostavené

**Běžný zásah trhne rukou.** Do rozkresleného tahu se přimíchá odchylka a zbytek dořeší hodnocení
kvality. Žádné nové pravidlo, žádné nové UI. Důsledek: pod palbou sešleš slabé kouzlo, v krytu silné.
*(Postavená je jen polovina: vzduch kresbu shodí celou. Tohle trhnutí rukou u ostatních kouzel zatím ne.
Ve dvou už to vyzkoušet jde.)* (Původně mělo být už nakreslené kouzlo nedotknutelné; od zavedení tierů
přímý zásah srazí držené kouzlo o tier.)

**Minimální vzdálenost odjištění** (~3 m), aby se nedalo spamovat z bezprostřední blízkosti.

**Obrana napříč cenami:** kolečko jako rychlý panický štít, Othala jako pořádná postavená hradba,
osobní štít, co pohltí poškození a chodí s tebou.

---

## Otevřené

**V aréně není o co hrát.** Žádný bod, co se drží, nic, co se sbírá. Plochy z kouzel teď aspoň dělají
**dočasné území** — místa, kam nechceš vstoupit, a místa, kam soupeře zaháníš — ale jen na pár vteřin.
Trvalý důvod někde stát pořád chybí, a za mě je to **největší chybějící věc**. S ním naráz dostanou smysl
kryty, průhledy, plochy i zábrany.

**Blízkost přebíjí všechno ostatní.** Na 10 m se střele uhne, na 6 m ne — doba letu klesá rychleji než
schopnost uhnout. A hlavně: couvání je nejvýš 4,3 m/s (se Shiftem) proti sprintu vpřed 7,2 m/s, takže **jakmile se k tobě někdo
dostane, nemůžeš odejít**. To není o obtížnosti, to je chybějící možnost.

**Slovník se hroutí na blízko.** Pod šesti metry není čas na nic delšího než nejrychlejší gesto, takže
ve vrcholu souboje ti mechanika vypne. Nabízené řešení: nechat hráče volit, jak rychle kreslí —
rychleji a špinavěji, nebo pomaleji a přesněji.

**Prahy nejsou kalibrované na skutečnou ruku.** Všechny pocházejí ze syntetického roztřesení. Nástroj
`Calibrate From Cast Log` je hotový a čeká na asi 40 skutečných tahů na symbol.

**Léčení schválně chybí.** V souboji dvou lidí prodlužuje remízy a odměňuje pasivnějšího, což je opak
toho, na čem hra stojí. Kdyby bylo potřeba, spíš pomalá regenerace bez gesta než kouzlo.

---

## Riziko, které rozhodne o osudu projektu

Malé PvP hry neumírají na špatný koncept, ale na prázdná lobby. Obrana patří do designu, ne do
marketingu: boti do zápasů od začátku, malé formáty (1v1 a 3v3, ne 5v5), a tréninkový nebo PvE mód, aby
hra dávala smysl i při nule hráčů online.

**Referenční bod:** Mage Arena (7/2025, hlasové castění, sólo vývojář, Unity) — 119 tis. kopií za první
týden, ~818 tis. celkem. Vydáno zjevně rozbité a lidem to nevadilo. Neprodalo se to proto, že bylo
vyladěné, ale proto, že to mělo jednu věc, kterou nikdo jiný neměl — a ta šla natočit na
třicetisekundový klip.

**Varovný protipříklad:** Arx Fatalis (2002) měl kreslení run myší, kritika ho milovala, komerčně
propadl. Rozdíl je v tom, že jeho selhání nebyla vtipná.
