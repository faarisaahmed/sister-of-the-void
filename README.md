# Sister of the Void

A Hollow Knight: Silksong mod that adds one crest, **Sister of the Void**: a
crest for the black-threaded world of Act 3. Hornet's needle throws void
tendrils instead of the white slash, her bind drinks the void out of
black-threaded enemies' attacks, and while the crest is on she wears a void
skin modelled on Lost Lace.

![Sister of the Void](screenshots/Sister%20of%20the%20Void%20-%20showcase.png)

| | |
| --- | --- |
| ![side slash](screenshots/Citadel%20-%20side%20slash.png) | ![pogo](screenshots/Abyss%20-%20pogo.png) |
| ![up slash](screenshots/Cradle%20-%20up%20slash.png) | ![bind](screenshots/Citadel%20-%20bind.png) |

## Installing

Needs [BepInEx 5](https://github.com/BepInEx/BepInEx). The Releases page has
two downloads. Unzip each and drop the folder inside into `BepInEx/plugins/`.

| download | folder | needs |
| --- | --- | --- |
| `SisterOfTheVoid-x.y.z.zip` | `SisterOfTheVoid/` — the crest: the plugin and its art | BepInEx |
| `VoidSister-skin-x.y.z.zip` | `VoidSister/` — the skin, a Stitchwork pack | Stitchwork |

The skin is an ordinary Stitchwork pack (`skin/` here, with its own README):
individual sprites, only the frames that differ from vanilla. Enable it in
Stitchwork's pack menu (`1` at the main menu) like any other.

They work apart. The crest alone leaves Hornet in red; the skin alone is an
ordinary Stitchwork pack. With both, she wears the skin all the time. To have it
only while the crest is equipped, open
`BepInEx/plugins/SisterOfTheVoid/skin.txt` in any text editor, change the last
line to `SkinOnlyWithCrest = true`, and start the game again. (Updating the mod
replaces that file, so set it again afterwards.)

The crest is owned from the moment a save loads; equip it at a bench.

The art is derived from Team Cherry's own sprites (the tendrils are the Pure
Vessel's, out of Hollow Knight). This is a free fan mod, not affiliated with
Team Cherry.

## The crest

Nine sockets: the silk skill in the eye at the centre, red at crown and tail (the
up and down attack bindings), three blue down the left flank and three yellow down
the right. Each is nested in a part of the creature rather than spaced on a ring.

```
                 ( R )          crown, between the horns

     (B)                 (Y)    shoulder coils

   (B)     ( skill )      (Y)   mantle crooks / the eye

     (B)                 (Y)    hip coils

                 ( R )          tail
```

It plays like no vanilla crest. The crest is built from a copy of the Hunter's,
which is where the needle's damage and Hornet's abilities come from, but
every attack is its own:

| | this crest | Hunter |
| --- | --- | --- |
| swing / recovery / next swing | 0.31s / 0.11s / 0.36s | 0.35s / 0.15s / 0.41s |
| side slash reach, width | 3.95, narrower | 3.63 |
| down attack | a fan of whips that carries her | a diagonal dive |
| sprint attack | rising slash, then a dive if it hit | a lunge |
| charged attack | 7.5 unit reach, 3 x 16 | two sweeps, 2 x 29 |
| bind | slower, drinks void, leaves her void-fed | plain |

## How it works

**The crest** is a runtime clone of the `Hunter` ToolCrest asset, appended to the
game's Master Crest List. Nothing about the inventory UI needs patching:
`InventoryToolCrestList.SetupCrests` instantiates one entry per crest in that list
and `InventoryToolCrest.Setup` instantiates one socket per `SlotInfo`, so a new
crest with a new socket count shows up and is selectable on its own. Cloning rather
than building a `ToolCrest` from nothing means it inherits a working
`HeroControllerConfig` and every other field the mod does not care about.

Only a crest at the bottom of an upgrade chain is ever cloned — `Instantiate` runs
`OnEnable`→`OnValidate`, which would otherwise register the clone as the *upgrade*
of whatever the source crest upgraded from, and make that predecessor hide itself.

**The art** is generated, not drawn: `tools/make_crest_art.py` renders the three
sprites a crest needs. Vanilla crest art (measured off `atlases_assets_assets`) is
authored at 100 pixels per world unit with a centred pivot, in pure white
`#FFFFFF` outline over flat grey `#848484` interior detail, with the interior of
each shape left transparent — so the generator draws to the same spec and the
sockets land exactly on the `SlotInfo` coordinates the plugin registers.

The design is a void mask. A mandorla eye holds the silk skill socket, ringed at
its heart and fanged above and below; a crown of horns rises off it under a second
smaller eye; coiled tendrils swirl at the shoulders and hips; broad mantles sweep
down each flank; barbed prongs drop from the chin. Interior spaces carry silk
webbing — radial threads with sagging spiral threads strung between them, clipped
to the inside of the shapes.

Everything is drawn from one primitive: a `barb`, a spike that tapers to nothing
as it curves. `frond` sweeps barbs along a spine, `swirl` runs a spine down a
logarithmic spiral, and `mandorla` closes two arcs into a point at each end. A
ribbon starts with a flat end cap, so any form that floats free rather than
growing out of another one tapers at *both* ends — otherwise its root reads as an
edge that simply stops.

The design is drawn large and scaled down at the end, which keeps every
proportion while landing on vanilla's size: the shipped sprite is 605 px against
Witch's 613. Stroke weights are quoted as they should look in the *shipped*
sprite and divided back out by `FINAL_SCALE`, so resizing the design never
changes the line weight. Sockets scale by a slightly larger `SLOT_SCALE`, since
the tool icons are a fixed size on screen and shrinking the crest would
otherwise crowd them.

Three things keep it from reading as a diagram rather than an emblem:

- **Sockets are nested in pockets, not spaced on a ring.** Each one sits in a
  part of the creature — the crown, a shoulder coil, the crook of a mantle, a hip
  coil, the tail — so their distances from centre are deliberately uneven. Vanilla
  draws no ring around a socket either: on the Reaper crest the tool icons simply
  sit in open space.
- **Barbs point away from the pockets.** `frond` takes an `away` point and picks
  each barb's edge from it, so a coil's barbs are thrown outward however the
  spiral happens to wind, instead of growing into the socket it wraps.
- **The centre is dense.** Vanilla crests fill their middles with ornament and
  radiate from there.
- **Grey is veining, not an outline echo.** Tracing the outline in grey just
  reads as the shape being filled in. Instead every spine is recorded as it is
  drawn and restruck as a thin centre line, with the silk threads crossing it —
  which is how the Hunter crest carries grey through its wings.

Because the sockets live in negative space, their exact spots depend on the
artwork. `solve_slots` searches the finished render for the roomiest point of
each pocket and uses that, so the art can be retuned without hand-chasing nine
coordinates; only the right half is searched and the result mirrored, keeping the
layout symmetric.

Two things are then checked every run, because neither is visible by eye. The
distance from each socket to the nearest ink, since a barb can grow into a
pocket — the in-game tool icons are about 0.38 world units in radius. And the
sprite XOR-ed against its own mirror: flipping a spiral needs both its start
angle and its winding reversed, and getting only one still looks like a plausible
coil. Both are reported; `STRICT=1` makes them fail the run.
`assets/crest_meta.json` records the solved coordinates, and `VoidCrest.Layout`
has to agree with it.

## The rules

It is a crest for fighting the void, and every rule leans that way.

**Void does not burn her.** A black-threaded enemy's hits normally cost two
masks whatever they were before. With the crest on they cost what they would
have un-threaded.

**Drinking the void.** Her bind heals the usual three masks but takes a
quarter longer. While it lasts, any black-threaded enemy's void attack that is
out near her - or comes out - is taken apart: it breaks up into motes, which
rise, gather, and run to the silk spool in the HUD. The spool fills as they
arrive, half a spool in all, once per bind. (Lost Lace and the Abyss's own
tendrils are not black-thread attacks and are not affected.)

**Void-fed.** A finished bind charges her: six needle hits or ten seconds,
whichever runs out first. Fed, she swings 12% faster, reaches 10% further, and
hits harder. In the HUD the coils round the spool turn to void and tendrils
take hold of her masks - see The HUD.

**A needle turned on the void.** Needle damage, as a multiplier:

| target | plain | void-fed |
| --- | --- | --- |
| black-threaded enemy | 1.0 | 1.25 |
| ordinary enemy, not threaded | 0.9 | 1.1 |
| bosses and anything the thread cannot take | 1.0 | 1.1 |

Measured in-game: bind 1.27s at vanilla speed, 1.58s with the crest; a
21-damage needle did 26 to a target on each of six fed hits and then stopped;
fed reach 3.63 -> 3.99; the charge also lapsed by itself after ten seconds.
The absorb has only been run with a simulated attack (`absorb` below), not yet
against a real black-threaded enemy.

Every number is a config key under `Bind`, and every patch is a no-op unless
the crest is equipped.

## The HUD

Each vanilla crest has its own frame round the silk spool, chosen by
`BindOrbHudFrame` from a fixed list of crests; one it does not know gets the
plain frame. While this crest is on, the plain frame is kept from drawing and
the crest's own is drawn exactly over it: thorned void coils clutching the
spool (`tools/make_hud_frame.py`, built on the game's own spool and spike so
it lines up pixel for pixel). The bind light, silk and masks are the game's.

**Void-fed.** The frame carries the crest's state, as the Wanderer's harp
strings and the Hunter's crescent do. The vanilla precedent for something
taking hold of the HUD is the Witch crest's curse, where a thick root winds
round the spool and creeps out from behind each mask (`HUD_Frame_Cursed`,
`HUD_health_cursed_full`). This is the same idea in void:

- the coils round the spool turn pitch black;
- thick, thorned, pitch-black tendrils creep out from behind every full mask,
  hug its edge, hook a claw over onto its face and keep shifting their grip
  (`tools/make_hud_masks.py`: three arrangements, six frames of creeping out
  and a twelve-frame loop, cut to the silhouette of the game's own mask sprite
  so they pass behind it);
- each held mask keeps its own colour, with a soft dark glow gathered round
  it (its own silhouette, blurred out, in black);
- beads of void hang about the held masks, thinning as the charge is spent.

Black cannot be seen against the dark the HUD usually sits over, and the
game does not solve that with an outline. Its own void - Lost Lace's tendrils
(`Lost Lace Ground Tendril`, atlas `abyss_last_dive`) - is flat black with a
thin dark-grey sheen just inside one edge, and is seen because a soft grey
light is laid behind it: the sprite `light_effect_v02` from the `core_glows`
atlas, as `bg_light` and `haze2` in the tendril prefabs. Its shade particles
(`Particle_Shade`) are plain black dots. The HUD already uses that same glow
sprite, stretched behind the masks when lifeblood overflows. So while she is
void-fed this does the same: that sprite, grey, behind the spool and drawn
out along the row of held masks, in the game's screen blend so it lightens a
dark screen and leaves a bright one alone. The tendrils and beads carry no
rim of their own.

When the charge runs out the tendrils draw back and the haze fades; a mask
that is lost drops its tendrils with it. Something worn over a mask, like the
Fractured Mask's skull, sits on top of the tendrils holding the mask beneath.

### How it attaches

- `HeroController.TakeDamage` - prefix: `DamagePropertyFlags.Void` is taken
  off the hit. The game sets that flag on every attack of a black-threaded
  enemy and turns any hit carrying it into a flat two masks.
- `BlackThreadState` - each threaded enemy holds its void attack as an object
  it switches on (`DoAttack`) and will switch off on request (`CancelAttack`).
  While she binds, those in range are cancelled and paid out as silk.
- The `Bind` state machine's `Bind Time Limit` - the deadline it stores on
  entering the charge - is pushed back in proportion each time a fresh one
  appears. The bind has no other clock.
- `HealthManager.TakeDamage` - prefix: the damage table, and the spending of fed hits. *Not*
  `ApplyDamageScaling`, the obvious place: it is three lines, the runtime
  inlines it, and a patch on it silently never runs.
- `HeroController.BindCompleted` - postfix: the void spattering off her, and the charge.
- `NailAttackBase.OnSlashStarting` / `HeroController.DidAttack` - postfix: fed reach and swing speed.
- The silk she winds round herself to bind (`Bind Effects/Bind Silk`) is tinted
  void-black while the crest is on.

**Harmony patching runs late, not in `Awake`.** Installing a detour JITs the
target method, which runs its declaring type's static constructor; doing that
during `Chainloader` is what bricked the game's localisation once already. The
patches go in on the first tick where `HeroController.instance` exists.

## The swing

Attacking with the crest throws void tendrils instead of the needle's white
slash. The art is Hollow Knight's own: the Pure Vessel's last-phase tendril
animation (`tendril0000`-`0007` in the `HK Prime Cln` collection), eight frames
of one thick black whip, blunt at the root and tapering to a motion-blurred tip.
`tools/make_void_fx.py` lifts those frames out of your copy of Hollow Knight
and packs two sheets into `assets/fx/`:

- `tendril.png` - the eight whip frames as Team Cherry drew them, laid on one
  canvas so the root stays put from frame to frame.
- `spine.png` - the same ink unbent into straight, pointed spines, for thrusts.

The sheets are built from the game's art, so they are not redistributable;
anyone else needs their own Hollow Knight to run the tool.

**Nothing about the attacks' timing or damage changes.** The vanilla slash
object still runs its animation, because that animation's events are what
switch the hitbox on and off; it is only kept from drawing
(`VoidSlashCloak`). The tendrils are aimed and sized off that same hitbox
polygon, so every attack works without a table of them, and what is drawn is
what can hit.

Each attack has its own motion, in `VoidFx.cs`:

| attack | what is thrown |
| --- | --- |
| side slash | the crest's own shape and rhythm - see below; a whip cracked down through the needle's arc with a lighter one chasing it; the alternate slash comes back up |
| up slash | whips crossing over her head |
| down attack | the crest's own - see below |
| sprint attack | the crest's own - see below: a rising slash with a whip dragged up through it, then a dive |
| charged attack | the crest's own - see below: two long tendrils thrown 7.5 units ahead, whipping while they are out, striking three times |

Tendrils start at Hornet's needle hand, not her centre - rooted at her centre
they came out of her forehead, since that is what leans into a swing. Which
frames play, how wide the arc is and how long each whip is are all drawn
fresh per swing, so two swings never match.

Droplets of void (`VoidParticles.cs`) are flung off every swing, spatter out of
whatever it hits, and drift up off Hornet while she is in the Void.

### The needle swings

The side, up and wall slashes are the crest's own copies of the Hunter's,
reshaped as a whip's: 9% longer along the swing and 14% narrower across it
(`SlashLength`, `SlashWidth`), so a side slash reaches 3.95 units against
the Hunter's 3.63. They come quicker too - a 0.31s swing, 0.11s recovery and
0.36s from one swing to the next (`SwingTime`, `SwingRecovery`,
`SwingCooldown`), a rhythm no vanilla crest has: between the Hunter's
0.35 / 0.15 / 0.41 and the Wanderer's 0.25 / 0.10 / 0.30. Void-fed, the gap
shortens by a further 12%.

### The down attack

Every crest pogos differently, and this one has its own (`VoidMoveset.cs`):
Hornet holds her place and throws a ragged fan of six whips over a third of a
circle on the side she is facing, from straight beneath her round to level in
front. The reach is short - 2.7 units against the Hunter's 3.6 side slash.

It bounces off whatever it touches, as every vanilla slash pogo does - the
game's own rule, untouched. The hitbox also covers a unit behind her heels,
where nothing is drawn: every vanilla down slash covers both sides, and the
fan alone stopped dead on the line under her. (Until 0.4.1 the bounce was
only given for targets judged to be below her. That judgement was made from
the nearest point of the target to her centre, which is her own centre once
she overlaps it - so close or large targets were struck without a bounce.)

It carries her: a small push the way she faces when it is thrown
(`PogoDrift`), and again on every bounce (`PogoBounceDrift`), so it cannot be
spammed on one spot.

The game picks a moveset by matching the crest's `HeroControllerConfig` against
a list of config groups on the hero. The crest gets a config of its own (the
Hunter's, with its own swing timings and the down attack switched from a dive
to a slash) and a group of its own (its own slashes and down slash). The down slash object is
cloned from the Wanderer's - the one vanilla down attack that is a plain slash
- with its hitbox redrawn as the fan, and Hornet's pose for it borrowed from
the same crest through a two-clip animation library.

### The sprint attack

Two halves (`VoidDash.cs`). The first is the Reaper's rising slash made
smaller: a beat of wind-up, then she is carried forward and up off the ground
with the swing - about half as high as the Reaper climbs (`DashRise`,
`DashCarry`). The second is offered only if the first struck an enemy, and
only while she is still in the air from it:
attack again within `DashFollowWindow` (or during the rise; it is remembered)
and she is thrown back off the enemy with only a little lift (`DashRecoil`,
`DashRecoilLift`), then down at it
needle first, the way the Wanderer follows its own sprint attack, with a
short bounce off whatever it hits so she comes back to the floor. The throw back is what keeps her out of the enemy: the
rise carries her onto whatever it struck, and a dive begun there starts
inside it.

Sprint attacks are run by the hero's `Sprint` state machine, which picks a
branch by asking in turn whether the Reaper, Wanderer, Beast, Architect or
Shaman crest is on and otherwise falls through to the Hunter's lunge. The
mod adds a question ahead of those and two states of its own, each one action
that does by hand what the vanilla states do with stock actions, using their
numbers: the Reaper's climb curve (2.5 -> 25 -> 7 over 0.3s) scaled down, its
x0.85-a-step slowing, the Wanderer's 45-forward 15-down throw. The slash
objects are copies of `Scythe/DashUpper Slash` and `Wanderer/RecoilStab`, so
hitboxes and timing are vanilla; Hornet's poses come from those crests'
animation libraries. `VoidDashAttack = false` keeps the Hunter's lunge.

### The charged attack

Two long tendrils, and nothing else: plain black ribbons tapering to a point,
thrown 7.5 units ahead of her (`LongReach`) and kept moving the whole time
they are out. A wave runs down each from root to tip, the two cross and
recross, the tips curl over, and then they are drawn back in (`LashTime`).

They are not frames. Each is a strip of mesh laid along a line that
`VoidLash.cs` works out afresh every step, so no two throws are alike. The
line is built from its direction at each point, not its height, so the
tendril keeps its length however it bends and reads as a whip being thrown
about. It is stepped at the rate of the game's hand-drawn effects
(`ChargeFps`) so it moves the way everything else on screen does;
`LashWrithe` sets how much it moves.

It strikes three times for 16 each on a full needle (`ChargeHits`,
`ChargeHitDamage` = 16/21; 4, 7, 10, 13 on the way up), where the Hunter's
is two damagers of 1.4 needles. The split is the game's own mechanism, lag
hits: the first hit is the tendrils landing, and the rest are played out on the
enemy itself a moment apart (`ChargeHitGap`) whether or not it is still in
reach - how the Architect's charged drill (0.55 + 3 x 0.5) and the Silk
charge (2.75 + 3 x 0.25) are built. So anything hit at all takes all three.
The slash object is the crest's own copy of the Hunter's, so the Hunter's is
unchanged. Void-fed, the whole attack spends one charge and all three hits
carry the bonus.

## Practice room

Press `F6` in game (`Practice / Key`) to be taken to a practice room: the
right half of the Citadel's grand gallery (`Song_25`), 150 units of dead flat
floor - picked by measuring every room's terrain colliders for the longest
clear level stretch. The nearest of the hall's own enemies, a Grand Reed, is
stood in front of her and frozen: it does not move, fight back or die, and
everything else alive in the hall is switched off (`PracticeRoom.cs`). Press
it again to be put back in front of it.

## Testing aids

`tools/savetool.py` reads and writes Silksong saves (BinaryFormatter envelope
around base64 of AES-ECB). `tools/give_all.py` maxes a save out and queues Act 3:

```sh
python3 tools/give_all.py "<save dir>/user2.dat"
```

It sets every ability, maxes each upgrade to the cap the game's own achievement
targets imply, unlocks all 66 tools and the nine ordinary crests, every map, and
all 10 bellway stations and 6 ventrica tubes.

Act 3 is not a flag you can set by hand — `GameManager.StartAct3()` rewrites
around sixty pieces of world state. But it runs itself on the next load when
`PlayerData.IsAct3IntroQueued` is true, and that is derived:
`blackThreadWorld && !act3_wokeUp`. Setting those two lets the game do its own
transition, including the opening scene. It also force-equips a Hunter crest and
strips equipped tools, so the void crest needs re-equipping afterwards.

## Building

Needs the .NET SDK. `Directory.Build.props` points at the game; override it with a
`LocalPaths.props` next to it rather than editing it in place:

```xml
<Project>
  <PropertyGroup>
    <GamePath>C:\Program Files (x86)\Steam\steamapps\common\Hollow Knight Silksong</GamePath>
  </PropertyGroup>
</Project>
```

```sh
python3 tools/make_crest_art.py          # regenerate assets/ (needs pillow, numpy, scipy)
python3 tools/make_hud_frame.py          # the HUD frame (reads the game's HUD atlas)
python3 tools/make_hud_masks.py          # the tendrils on the masks (same atlas)
python3 tools/make_sister_skin.py        # the skin pack, into <game>/Packs/VoidSister (a built copy is in skin/)
python3 tools/make_void_fx.py "<.../Hollow Knight_Data>"   # the tendril sheets (needs UnityPy and Hollow Knight)
dotnet build SisterOfTheVoid -c Release  # builds and copies into BepInEx/plugins/
python3 tools/package.py "<game folder>"  # the release zips, into dist/
```

The build copies `SisterOfTheVoid.dll` and `assets/*.png` into
`BepInEx/plugins/SisterOfTheVoid/`. The plugin reads the PNGs from disk at runtime,
so editing the art only needs the generator re-run, not a rebuild.

## Configuration

`BepInEx/config/com.faaris.sisterofthevoid.cfg`, written on first run.

| key | default | meaning |
| --- | --- | --- |
| `Crest / UnlockAllSlots` | `true` | Start with all nine sockets usable. Set `false` to start with five — both red, the centre skill, and one each of blue and yellow — and leave the four corner sockets locked, the way vanilla crests grow. |
| `Swing / TendrilSwing` | `true` | Tendrils in place of the vanilla slash effects. |
| `Swing / VoidPlunge` | `true` | The crest's own down attack. Off keeps the Hunter's dive. Applies on next launch. |
| `Swing / PogoDrift`, `PogoBounceDrift` | `5`, `7` | How hard the down attack pushes Hornet forward when thrown and when it bounces. |
| `Swing / TendrilThickness`, `TendrilFps`, `TendrilReach`, `TendrilRootHeight` | | Look of the tendrils. |
| `Swing / VoidDroplets` | `true` | The void droplets. |
| `Bind / BindSlow`, `DrinkSilk`, `DrinkRange`, `VoidWard` | `0.25`, `0.5`, `14`, `true` | How much longer the bind takes; silk for a void attack drunk mid-bind, as a share of the spool; how near the attack must be; whether void hits lose their two-mask rule. |
| `Bind / FedHits`, `FedTime`, `FedDamage`, `FedDamageOther`, `UnvoidedDamage`, `FedReach`, `FedHaste` | `6`, `10`, `0.25`, `0.10`, `0.90`, `0.10`, `0.12` | The void-fed charge: hits, seconds, bonus against threaded enemies, bonus against everything else, the plain multiplier against un-threaded ordinary enemies, reach and swing speed. |
| `Swing / LongReach`, `LongReachHeight`, `LashTime`, `LashWrithe`, `ChargeFps` | `7.5`, `2.2`, `0.62`, `1`, `18` | The charged attack: how far its two tendrils reach, how tall its hitbox is, how long they are out, how much they move about, and how many times a second they change shape. |
| `Swing / ChargeHits`, `ChargeHitDamage`, `ChargeHitGap` | `3`, `0.762`, `0.09` | The charged attack's damage: how many hits, each as a share of the needle's, and the seconds between them. Applies on next launch. |
| `Swing / VoidDashAttack`, `DashRise`, `DashCarry`, `DashFollowWindow`, `DashRecoil`, `DashRecoilLift` | `true`, `0.5`, `40`, `0.3`, `1`, `0.25` | The crest's own sprint attack: on/off (next launch), how high against the Reaper's, how fast forward, how long the dive is on offer, and how hard she is thrown back off the enemy before it and how much height that gives her. |
| `Swing / SwingTime`, `SwingRecovery`, `SwingCooldown`, `SlashLength`, `SlashWidth` | `0.31`, `0.11`, `0.36`, `1.09`, `0.86` | The needle swings: how long one lasts, how long she is held after it, the time between swings, and the slashes' reach and width against the Hunter's. Applies on next launch. |
| `Visuals / HudFrame` | `true` | The crest's HUD frame and fed-state effects. |
| `Visuals / HudHaze` | `0.7` | How bright the soft haze behind the HUD's void is while void-fed. It is what lets black be seen on a dark screen; `0` removes it. |
| `Visuals / HudMaskGlow` | `0.7` | How strong the soft dark glow round each held mask is while void-fed; `0` removes it. |
| `Debug / ForceEquip`, `LiveConfig`, `LogSlashes`, `ShowHitboxes`, `Mute`, `Command` | off | Testing aids: equip without a bench, re-read config while running, log attacks, outline hitboxes, hold volume at zero, and one-shot commands (`silk`, `hurt N`, `god`, `goto <scene> <gate>`, `summon`, `enemies`, `fed [N]`, `absorb [dist]`, `thread`, `hud`, `fsm <name>`, `charge`). |
| `Skin / SkinPackId` | `faaris/VoidSister` | Which Stitchwork pack `skin.txt` applies to, as `author/name` from its `pack.json`. |

Turning `UnlockAllSlots` off after a save has already unlocked the sockets will not
re-lock them — unlock state lives in the save, and the mod only ever adds to it.

## Known limits

- The crest counts toward the `ALL_CRESTS` achievement's denominator. Since it is
  always unlocked it contributes to both sides, so it cannot block the achievement.
- The skin generator borrows the atlas reader of a sibling project (`../void-skin/tools`), which is not in this repository.
