# Sister of the Void Crest

A new crest for *Hollow Knight: Silksong*, made for the black-threaded world of
Act 3. With it on, Hornet's needle throws void tendrils instead of the white
slash, and her bind feeds the void into her masks.

**This is an early version.** It works, but expect rough edges, and expect
things to change.

![down attack in the Abyss](https://raw.githubusercontent.com/faarisaahmed/sister-of-the-void/main/screenshots/Abyss%20-%20pogo.png)

## Getting it

The crest is yours as soon as a save loads. Equip it at a bench.

It has seven tool sockets: the Silk Skill, three blue and three yellow. There
are no red sockets.

## The attacks

Every attack is the crest's own.

| attack | what it does |
| --- | --- |
| **Needle swings** | Quick whips: a little faster than the Hunter's, a little longer, and narrower. |
| **Down attack** | A fan of six whips, from straight below her round to level in front. It bounces her off whatever it hits, like any pogo, and carries her forward a little each time. Short reach. |
| **Sprint attack** | A rising slash that lifts her forward and up. If it hits, attack again while she is still in the air: she is thrown back off the enemy and dives at it needle first. |
| **Charged attack** | Two long tendrils thrown far ahead of her, about twice the reach of a swing. Whatever they touch is hit three times, each for about three quarters of a needle hit. |

| | |
| --- | --- |
| ![side slash](https://raw.githubusercontent.com/faarisaahmed/sister-of-the-void/main/screenshots/Citadel%20-%20side%20slash.png) | ![up slash](https://raw.githubusercontent.com/faarisaahmed/sister-of-the-void/main/screenshots/Cradle%20-%20up%20slash.png) |

## The bind

The bind heals the usual three masks, but takes a quarter longer.

**It guards her from the void.** While she is binding, a hit from a
black-threaded enemy takes no masks. It still breaks the bind, and the silk is
still spent. (A few late foes are void through and through, not threaded.
Their hits are not held off.)

**It leaves her void-fed.** A finished bind leaves void on every mask she has.
Each mask's void is one stronger needle hit, so healing up to five masks gives
five hits.

One is used up whenever:

* a needle hit lands,
* she loses a mask, or
* two seconds pass with neither. The clock starts again after each one.

While any are left she swings 12% faster, reaches 10% further and hits harder
(see the table below). The HUD shows the count: void tendrils hold each mask
that still carries a hit, and the last one draws back as its time runs out.
A charged attack uses one, and all three of its hits are stronger.

So it rewards binding at high health and then not getting hit.

![bind](https://raw.githubusercontent.com/faarisaahmed/sister-of-the-void/main/screenshots/Citadel%20-%20bind.png)

## Against the void

A black-threaded enemy's hit normally costs two masks, whatever it cost
before. With the crest on it costs what it would have without the thread.

Needle damage, against a normal crest's:

| target | normal | void-fed |
| --- | --- | --- |
| black-threaded enemy | 100% | 125% |
| ordinary enemy, not threaded | 90% | 110% |
| bosses, and anything the thread cannot take | 100% | 110% |

## Good to know

* All seven sockets are open from the start.
* Lifeblood masks hold no void.
* With the Multibinder, each mask's void lasts 2.7 seconds instead of 2.
* Every number here can be changed in
  `BepInEx/config/com.faaris.sisterofthevoid.cfg`, made the first time the
  game runs with the mod.

## The skin

Hornet stays red with this mod alone. The black skin in the pictures is
[Sister of the Void Skin](https://thunderstore.io/c/hollow-knight-silksong/p/faarisaahmed/Sister_of_the_Void_Skin/),
a separate pack made to go with the crest.

Found a problem? Report it on [GitHub](https://github.com/faarisaahmed/sister-of-the-void/issues).

A free fan mod, not affiliated with Team Cherry. The art is derived from Team
Cherry's own sprites.
