# Parkour classes

Twenty-five classes on top of `ParkourMotor`: Fighter, Duelist, Rogue, Ranger, Monk, Boxer, Karate, Taekwondo, Capoeirista, Brawler, Gymnast, Sorcerer, Trapper, Tinkerer, Bard, Wizard, Cartomancer, Generalist, Stick Fighter, Grappler, Jiu-Jitsu Fighter, Gunslinger, Shieldbearer, Staff Fighter and Luchador. Each plays differently on the same pad.

## Two stances

**Traversal** is plain parkour. **R3** locks on to the nearest opponent and draws weapons: that is **combat**, and the class takes over
X, Y, B, RB, LB, LT and RT. No opponent is needed. **LT** or **RT** (on a keyboard, either mouse button) draws and acts in the same press, and being hit draws too.
Weapons stay out until R3 puts them away: one press with nobody near, two with someone to lock on to first. `StandDownTime` puts them away by themselves after that many quiet seconds.
A press that can't do anything says why on the pad panel: a cooldown, no arrows, too little mana. A kit of your own does it with `WhyNot` and `Host.Say`.
While hanging, vaulting, wall-running or climbing, the buttons are always parkour's, so B still drops from a ledge.

## Gamepad layout

Buttons below have their Xbox names. On a Nintendo-style pad, read them by position: A is the bottom one (`PadButtons.NintendoStyle` relabels the panel).

The same in every class: left stick moves, **A** jumps, vaults and climbs, **R3** locks on, **flicking the right stick** changes target.

| Button | Traversal | Fighter | Fighter, RT held | Rogue | Rogue, LT held | Grappler | Grappler, holding someone |
|---|---|---|---|---|---|---|---|
| X | Dash | Light attack, 3-hit chain | Spin | Off hand | | Palm strike. Running: clothesline | Throw (toward the stick) |
| Y | Free-running | Heavy attack | Leap | Main hand | | Shoulder charge. Running: dropkick. Off a height: flying elbow | Slam |
| B | Slide, crouch, drop | Two-handed shove | Bash | Takedown from behind, else shove | | Grab what you aim at. Running: tackle. Off a dodge: Rock Bottom. At someone down: mount | Drop |
| RB | Flip | Dodge roll | Dodge roll | Sidestep | Sidestep | Dodge roll | Suplex. From behind: belly-to-back throw |
| LB | Ragdoll | War cry | Throw knife | | | Taunt. Disarm, when they have a weapon | Spinebuster |
| LT | | Guard | | Aim knives | | Guard | Pin |
| RT | | Skills (hold) | | Throw knife | Throw knife | Command grab | Lift overhead: X then hurls, Y slams down |
| L3 | Sprint | Sprint | Sprint | Stealth | Stealth | Sprint | Sprint |

The newer classes. LT and RT work in every move but limb climbing and going limp, so they are live in a wall run or a slide.

| Button | Ranger | Monk, Boxer, Karate, Taekwondo | Sorcerer | Trapper | Tinkerer |
|---|---|---|---|---|---|
| X | Bow shove | Elbow | Quick bolt: feeds the ring | Hatchet | Shove |
| Y | Kick off: spring back | Knee | Set alight: the next spell burns | Set: the picked trap | Scout: flies along and shoots. Again: call it back |
| B | Read the ground | Palm. Monk, with the stick sideways: cartwheel kick | Push | Spring a trap by hand, or take back one close by | Fit: the picked part to the nearest machine |
| RB | Dodge roll | Slip toward the stick | Sidestep | Dodge | Dodge |
| LB | Next arrow: tap. Hold to pick | Iron stance or flow stance | Next shape: tap. Hold to pick | Next trap: tap. Hold to pick | Next part: tap. Hold to pick |
| LT | Draw (hold) | Parry | Blink | Lure | Lure |
| RT | Snap shot | Power (hold). In a parkour move: kick | Gather (hold), let go to cast | Throw it. In a parkour move: stick it here, or throw it with nothing in reach | Squire: throw it where it should stand |

| Button | Bard | Wizard | Cartomancer | Generalist | Gymnast |
|---|---|---|---|---|---|
| X | High note: a dart | Fire: burns, bursting, cone | Card cut | Quick shot, cut, bolt or snare | Cartwheel kick, toward the stick |
| Y | Middle note: a wave ahead | Air: pushes, swift, bolt | Hold a card: keep one aside, or swap it back | Power shot, heavy cut, nova or thrown snare | Handspring kick with both feet |
| B | Low note: a ring round you | Water: slows, seeking, ring | Play the hand: pair, run of three, flush of three | Shove | Leg circles (hold): trips |
| RB | Dodge | Sidestep | Dodge | Dodge roll | Flip toward the stick. Hold: straight, sideways twists |
| LB | Next song: tap. Hold to pick | Earth: stuns, lasting, ward | Next card: tap. Hold to pick | Next tool: tap. Hold to pick | Handstand. On your back: kip-up |
| LT | Play again: a song you have played, for 20 | Prepared spells (hold) | Trick: throw and draw | Last tool: swap back | Spring over someone, off their shoulders |
| RT | Finale: spends the crescendo | Cast what is written, or the next prepared | Play: the picked card | Use: the tool in hand, in any move | Stick the landing: spends the routine |
| L3 | Play freely, see Music | | | | |

| Button | Capoeirista | In a cartwheel | In a handstand |
|---|---|---|---|
| X | Crescent kick. Stick forward: push kick | Cartwheel kick | Heel drop on whoever is in front |
| Y | Compass kick, over both hands | | Leg spin, all round |
| B | Low sweep | | Down, and into a sweep |
| RB | Low turn toward the stick | | |
| LB | Cartwheel toward the stick. Without it: handstand | | Come down |
| LT | Duck (hold): blows to the head and body pass over | | |
| RT | Scissor takedown: flies in at the legs. In a parkour move: kick | | |

Any other button pressed in a cartwheel comes out as it ends, quicker and harder.

| Button | Staff Fighter |
|---|---|
| X | Long sweep, side to side. The third knocks back |
| Y | Overhead smash. In the air: drop smash |
| B | Low sweep: takes the legs. In the air: vault kick |
| RB | Dodge roll |
| LB | Whirl: all round |
| LT | Block (hold). In the air or a parkour move: spinning guard |
| RT | Pole vault, out of any parkour move too |

| Button | Brawler | Brawler, holding someone | Brawler, with a prop |
|---|---|---|---|
| X | Wild swing: wide, one hand and then the other | Headbutt | Swing it. A heavy one can't be |
| Y | Haymaker, much sooner after two swings. Back to a wall: off the wall | Face smash at a table, rail, car or wall, else a knee | Smash it over them, which breaks it. A heavy one: slam it down |
| B | Boot, into a wall or a person | Boot them off | Boot |
| RB | Dodge roll | Throw (toward the stick) | Dodge roll |
| LB | Pick up the prop in reach, else grab by the scruff | Let go | Put down |
| LT | Guard (hold). In a parkour move: flying boot | | Hide behind it (hold): it takes the blows until it breaks. In a parkour move: flying boot |
| RT | Shoulder rush, into a wall. In a parkour move: snatch the prop in reach, else a diving tackle | Bum's rush, head first | Throw it, in a parkour move too |

A class that fights with props says so with `ClassKit.UsesProps` and gives `Host.Props` its orders: `Take`, `Swing`, `Swing(over: true)`, `Throw`, `PutDown`, `Raised`.

| Button | Shieldbearer |
|---|---|
| X | Shield bash, backhand, shove. Without the shield: fists |
| Y | Rim strike: breaks balance |
| B | Shield charge. In the air: a dive |
| RB | Dodge roll |
| LB | Shield slam: a ring round you |
| LT | Raise shield (hold). Look down to guard the legs |
| RT | Throw shield. Again: call it back |

| Button | Stick Fighter |
|---|---|
| X | Left stick |
| Y | Right stick |
| B | Disarm. Nothing to take: wrist crack |
| RB | Side step |
| LB | Whirl, all round |
| LT | Cross block (hold), parry as it goes up |
| RT | Drumroll (hold). In a parkour move: flying double |

Hanging from a ledge, LT or RT pulls whoever stands above off it.

| Button | Luchador | High up, or out of a parkour move |
|---|---|---|
| X | Chop, chop, big chop | |
| Y | Hurricanrana: over they go, legs round the neck | |
| B | Dropkick. At a run or in the air it flies further | |
| RB | Tumble | |
| LB | Leap. By a wall, a table or somebody: springboard off them | |
| LT | Shooting star | Moonsault off the wall or the ledge |
| RT | Plancha: a flying body press | Over 1.5 m up: frog splash |

A dive turns toward whoever is ahead and hits 15% harder for each metre it comes down. The ones who dive don't get hurt by the fall. `LuchaRules.Now` has the numbers, and the demo has them under **Flying moves**.
A table is anything 0.7 to 1.35 m high.

RB while sprinting slides in combat, for every class.

These tables are in the demo's pause menu and in [a sheet to print](../../docs/gamepad-sheet.pdf), both made from each kit's `Sheet`. `PadSheetView` shows a page in your own menu.

On a keyboard: X left mouse, Y `F`, B `E`, RB `C`, LB `G`, LT right mouse, RT `Q`, L3 `Z`, R3 `Tab`.
To move a button for every class, change `PadLayout.For`. A press up to 0.18 s early still counts.

## The classes

| | Agility | Health | On foot | In a fight |
|---|---|---|---|---|
| Fighter | 9 | 130 | Climbs, vaults, rolls, runs up walls | Guards, three skills with cooldowns |
| Duelist | 11 | 100 | Everything | The sword is the class. A cut stopped with the blade opens a riposte, two beats take the weapon |
| Rogue | 12 | 85 | Wall-runs, cat leaps, air dash | Alternate X and Y for up to +40%; double damage from behind; knives stick in walls and can be climbed |
| Ranger | 11 | 95 | Everything | Arrows that stick in walls as climbing holds, and lines anyone can climb or slide down |
| Monk | 13 | 100 | Everything | Slips and parries open elbow, knee and palm; strikes in every move; floors, never kills |
| Boxer | 10 | 100 | Everything | A Monk with hands only: slips, counters, a loaded punch. Jab, cross, hook and uppercut from a real boxer. Body shots, rolls, feints and a clinch, below |
| Karate | 11 | 100 | Everything | Few blows, each with the whole body: a lunge punch that closes the distance, three kicks, and a block that opens one very hard reverse punch. Real katas behind the moves |
| Taekwondo | 13 | 100 | Everything | A Monk who kicks, further and higher, and out of a full turn |
| Capoeirista | 15 | 100 | Everything | A Monk who never stands still: sways, sweeps from under blows, kicks out of cartwheels and handstands |
| Gymnast | 17 | 80 | Everything | Links different moves into a routine, bars and walls included, and spends the score on a stuck landing |
| Brawler | 9 | 120 | Climbs, vaults, rolls, runs up walls | Fights with bottles, chairs and barrels, and sends people into walls, tables and each other. Swinging and rushing don't stop for light blows |
| Sorcerer | 12 | 90 | Everything | Holds one spell in a ring that closes: let go on the gold. Moving fills it faster |
| Trapper | 10 | 100 | Everything | Bear trap, tripwire, launcher and grease, set, thrown or stuck to a wall; a lure to bring them in |
| Tinkerer | 10 | 90 | Everything | A Trapper whose traps are machines: a scout that shoots, a squire that holds, parts to fit |
| Bard | 9 | 100 | Everything | Three notes make a song. On the beat they hit three times as hard. L3 plays any instrument for real |
| Wizard | 6 | 85 | Everything | Writes spells a glyph at a time, casts them again, and prepares them for later |
| Cartomancer | 10 | 95 | Everything | A real deck of 52: suits, court cards that fight, and hands |
| Generalist | 9 | 105 | Everything | Bow, blade, bolt and snare. A different tool right after another hits harder |
| Stick Fighter | 12 | 95 | Everything | Two short sticks that never stop: each blow quickens the next, three strings end in something nastier, and B takes the weapon out of a hand |
| Grappler | 8 | 120 | Climbs, vaults, slides, no wall tricks | Grabs go through guard; walls and other people do the damage |
| Jiu-Jitsu Fighter | 10 | 105 | Climbs, vaults, slides, no wall tricks | Gets them down, then breaks an arm or a leg, or chokes them out |
| Gunslinger | 11 | 90 | Everything | Shoots in every move; dives; slows time in the middle of one |
| Shieldbearer | 8 | 125 | Everything | A raised shield stops blows and shots where it is held. Thrown, it glances from foe to foe and flies home |
| Staff Fighter | 12 | 105 | Everything | A long staff in both hands: wide sweeps, and pole vaults out of any parkour move |
| Luchador | 13 | 95 | Everything | Flies at people off walls, tables and ledges. The longer the fall the harder it lands, a table under them breaks, and a miss leaves them on the floor |

The Boxer and Taekwondo, past what the Monk has:

| Buttons | Move |
|---|---|
| Boxer: stick back + X, Y or B | Body jab, cross or hook. Drains stamina; at nothing they fold |
| Boxer: LT + X, Y or B, or RT let go before a loaded punch lands | Feint. They guard high over nothing, and body shots go under it |
| Boxer: RB held | Rolls under whatever is coming, blades included. A punch out of it comes up as a rising hook |
| Boxer: LB held | Clinch: own breath back, theirs lost. Let go, or punch, to break. The Grappler's is LT in a headlock |
| Taekwondo: B | Spinning back kick |
| Taekwondo: stick back + Y | Spinning hook kick, to the head |
| Taekwondo: stick forward + Y | Tornado kick, with room to jump. Up close it stays a round kick |
| Taekwondo: B at a run, RT in a wall run | 540 kick |

The Fighter fights with a knife, and carries two to throw.

### Stick Fighter

- **Strings:** X X Y is a temple shot (stuns), X Y X Y a four count (breaks poise), Y Y X a knee breaker (slows). The button that would finish one is named for it on the pad panel.
- **Tempo:** every blow within 0.8 s of the last makes the next 6% faster, five times over.
- **Disarm:** `ClassController.Disarm(foe)`, for any class. A knife or sword is taken with `TakeWeapon`, so it starts at no familiarity, and put by. A class's own weapon (bow, staff, hatchet, instrument, sticks, a drawn sword) is knocked away for `PickUpTime` (3 s): it can move and dodge until then, but not attack. Fists are nothing to take. After a parry it is quicker and leaves them reeling.
- **In motion:** RT is a flying double in the air, a shin rap from a slide, and an ankle rap from a ledge.

`tests/stick_fighter_test.tscn` covers it.

## The shield

Raised, it takes the whole blow for some stamina. Looking level it covers head, torso and arms; looking down, torso, arms and legs. Crouched, sliding or charging it covers all of you. Nothing covers the back.
Raised within 0.2 s of a blow, it costs nothing, throws the attacker off balance and sends a shot back to whoever fired it.

Thrown, it flies up to 18 m, glances off walls and on to the next foe in sight within 8 m, three times, then flies back to the hand by itself and hits for half on the way. **RT** calls it back early.
Until it is back there are fists and no block. It goes round walls, then through them, so it can't be lost.

`ShieldRules`, and *Shields* in the demo's pause menu, sets the bounces, the window, what a block costs and lets through, whether it covers only where it is held, and whether it comes back by itself. If not, it lies where it fell until walked over or called.

## Capoeira

The Capoeirista sways back and forth (`Ginga`). A kick thrown at the end of a sway is on the beat: a third harder, a little quicker, and each one in a row makes the next quicker still, up to five.
A sweep on the beat, out of a duck or a cartwheel, or under someone's own blow always trips. Kicks run into each other, but not into the same one again.
Its pause menu group has the sway, the beat, the drum, running on, ducking and tripping, each with a toggle or a slider (`Ginga.Rules`).

Each move is one `Move` in `CapoeiristaKit`, with its own label, cost, strike and method, so it can be taken out of the class by itself. What each one needs beside that:

| Move | Needs |
|---|---|
| Crescent, push and compass kick | Nothing. `Ginga` for the beat |
| Low sweep | Nothing. `Ginga`, a duck or a cartwheel for the sure trip |
| Scissor takedown | Somebody within 3.8 m to fly at. Without them it goes where you face |
| Duck, low turn | `Combatant.Ducking`; `ClassKit.StepClip` |
| Cartwheel, and its kick | Agility 6, two good arms and legs, `ParkourMotor.TryCartwheel` and `TryKickFromCartwheel` |
| Handstand | Agility 9, `TryHandstand` |
| Heel drop, leg spin, down into a sweep | The handstand |

## Getting used to weapons

Strikes with a `Weapon` teach it (`Xp`) and are quicker, stronger and wider the better it is known; see Familiarity in the main README.
Shoves, bashes, cries, grabs and throws teach nothing.

| | Learns faster |
|---|---|
| Duelist | Swords x2.5 |
| Rogue | Blades x1.5 (daggers, thrown knives) |
| Fighter | Blades x1.25 (knife), unarmed x1.25 (heavy, spin, leap, left hand) |
| Stick Fighter | Sticks x1.5 |
| Grappler, Brawler | Unarmed x1.5 |
| Luchador | Unarmed x1.3 |
| Gunslinger | Handguns x1.5 |
| Staff Fighter | Staffs x1.5 |

## Pushing

Without a class or with weapons away, running into someone shoves them with both hands (`Shover`). It costs stamina, and for 1.2 s
after it a hit on the one who shoved does half as much again (`Combatant.Exposed`, `CombatRules.ExposedMult`).

## Character stats

`Combatant.Stats` (`CharacterStats`) rates Strength, Endurance, Wisdom, Charisma, Intellect and Willpower from 1 to 20 beside the motor's Agility — seven stats in all. 8 is normal and changes nothing.

| | At 1 | At 20 | What it does |
|---|---|---|---|
| Strength | Throws x0.7, grip x0.6 | x1.6, x1.8 | Throw speed and damage, how slowly they escape, the heaviest `Weight` that goes overhead (a quarter of the rating) |
| Endurance | Stamina cost x1.4, holds x0.6 | x0.5, x2 | Stamina spent and regained, how long a hold lasts |
| Wisdom | No warning | 1.9 s | How early an escape or a blow is announced |
| Charisma | 2% health | 40% | The health under which a taunted enemy gives up |
| Intellect | Research x0.6, map memory x0.5 | x1.8, x2 | Research, appraisal, how long an unsketched map stays accurate, craft quality (derived scales; no kit reads them yet) |
| Willpower | Mana-burn tolerance x0.6, hold escape x0.7 | x1.8, x1.6 | Bearing mana burn, resisting fear, refusing a hold, working while hurt (derived scales; no kit reads them yet) |

## Health for each body part
Every fighter's `Combatant.Wounds` keeps the health of the head, torso, arms and legs beside the overall health. The rules come from Iron Sparrow's `wounds.js`.

- **Where a hit lands:** a `HitInfo` can say it two ways. `At` is the point it touched: the part there is looked up, standing, crouched, floored or held, and the head takes double and a limb 60%. `On` names the parts, and the damage stays as written, shared among them. `Strike.On` does the same for a move. With neither it is the torso. A guard costs the arms.
- **Aiming:** `Striker.Aim` picks the part a blow with the hands goes for. `ClassController` goes by the camera, as grabs do: up is the head, level the torso, down an arm and then a leg.
- **Wounds:** blades, bullets and arrows (`Cuts`) can leave a part bleeding, which drains health until it clots. Hard blows and falls break limbs. A part at 0 is crippled.
- **What they do:** one hurt leg means no sprinting and 70% speed, two mean 50% and no jumping. Each hurt arm weakens blows and makes aim and reloading worse, and two stop climbing. Rest mends them once the bleeding stops. `Restore` makes everything whole.
- **On the body:** `WoundMarks.On(fighter, skeleton)` leaves a gash, a hole or a bruise where each hit landed. Bleeding ones run, and all fade as the part heals. `HitInfo.Along` is the way a blade went, without it a cut is a hole. Decals need the Forward+ or Mobile renderer.
- **Limp limbs:** a broken arm or leg hangs loose while its owner fights on (`LimpLimbs.On(fighter, skeleton)`, which swings it by hand, with no physics bodies). Blows go over to the good arm, and with none left to the forehead. Enemies with two limp arms no longer guard. A sword needs the right arm, and picking things up needs both.
- **Crawling:** both legs broken, or one with `CrawlLegs = 1`, puts them on the floor; on one they limp (`Combatant.Limping`). They crawl after you, swipe at your shins, drag at your ankles, or bite with no arm left (`LowBlow`). Mount one, or kick it.
- **For the player:** neither happens to the player unless `PlayerToo` is on. A player who crawls can't use class moves.
- **Off:** `Wounds.Enabled = false` leaves the single health bar. Joint locks still break limbs then, and those hang limp; blows no longer break any. It is a switch in the demo's pause menu.
- **Harsher or milder:** `Wounds.Rules` has the damage to heads and limbs, toughness, bleeding, breaks, how much wounds hold you back, and healing. The demo has a slider for each under **Body parts**.

## The Ranger's line
A line arrow leaves its near end in the Ranger's hand. A ring shows just where on the floor or a wall it would be tied, within 2.2 m, and how the line would run from there: green when it would hold, red with the reason when it wouldn't (out of reach, too short, too far, something in the way, something that moves). RT ties it there, and LT lets it go and gives the arrow back. Rolling, being hit or walking out of its 20 m drops it.

## Leaning over a ledge
Aim a pistol, bow or spell more than 50° down with an edge within 0.6 m ahead and the upper body leans out over it, up to 35°, hips forward and feet staying put, so the shot clears the edge. `ClassController.LeansOut` turns it off, and `LeaningOut` says how far it is.

## Called shots
With a target locked, a small push of the right stick, or 40 pixels of mouse, moves the aim to the next part of them that way and it stays there: up from the torso is the head, aside an arm, down a leg. A full push aside changes target, and the part called stays called. Blows, shots, grabs and sword swings go for that part, and `PartGlow` lights it. The pad rumbles more the nearer the push is to changing target, and the view swings over to the next one in 0.22 s, easing in and out. With no lock, the crosshair picks it. While LT steers the sword, the stick is the blade's.

- **In your own game:** `ClassController.Called` is the part picked and `PartCalled` says when it changes. Send mouse movement to `CallBy` while `Calling`, and keep the camera still. `CalledShots = false` turns it off.
- **Slips:** a kit's `Lean` bends the body through `SlipBody`. While that takes the head off the line (`Combatant.HeadOffLine`), blows and shots at the head go past it.

## Hit impact
`HitImpact` makes blows land. Damage, stun and knockback stay as they are; it is only what is seen, heard and felt, and it grows with the blow (`Strength`, 0 to 1).

- **Freeze:** the game all but stops for 30 to 120 ms. The last blow freezes longer, blocks, arrows and quick flurries shorter. `SlowMotion.Freeze` does it.
- **Whoever is hit** shivers in the freeze and is then thrown by the part it landed on: a head whips round, a leg gives way (`React`).
- **Camera and controller** shake, through `ImpactFx`. Its own switch still turns both off.
- **Sparks** fly where it touched: pale for fists, red for blades, steel for a parry or a blade on a guard. Heavy ones add a ring and a low thump.

It is for the blows the player deals and takes, less of it from 4 m off and none from 16 m. Add one node with `Self`, `Time`, `Impacts` and `Sounds`, then `Watch` everyone who can be hit, as `DemoPlayer.Hear` does. For anything that isn't a fighter, call `Feel(where, 0 to 1)`.
`HitImpact.Enabled` and `WhenHit` are switches and `HitImpact.Rules` has a strength for each part. In the demo they are in the pause menu under **Hit impact**. `tests/hit_impact_test.tscn` covers it.

## Sword

Any class can draw it: **D-pad right** (4), again for the class's own weapons. The blade is really where it looks to be, and only what it touches counts.
While it is out it has LT and X, and B when blades are locked or caught. The class keeps its other buttons.

| | Button | |
|---|---|---|
| Steer | LT held, right stick or mouse | Puts the blade anywhere round you: upright at your sides, level overhead |
| Swing | X | From where the blade is to the other side. In the middle it thrusts, with LT let go it cuts down from the right. Walls stop it |
| Block | LT, the blade in the way | On the wrong side, or with LT let go, it stops nothing. Fists and knives count too |
| Parry | Move the blade into the cut as it comes | Knocks it away and leaves them open |
| Blade lock | Both swing at once | Mash X. Strength decides, or B shoves free for stamina |
| Crossguard | Catch the cut close to the hilt | Their blade is held. B wrenches it from their hand. Caught yourself, mash X |

It is learned like any weapon, fastest by the Duelist. Taken from someone's hand it is a strange one. Knocked from yours, it is back at the hip after `FetchTime`.
**Sword yard** in the demo has a swordsman, and a practice post that attacks from every side in turn. Its lamp shows which side is next.

In your own game: `Sword` is a node with `Steering`, `Steer`, `Swing`, `Break` and `Tick`, for players and enemies alike. `SwordArms` draws it in a humanoid's hands and `SwordDrill` fences for an enemy. Times, damage and how forgiving blocks and parries are, are its exports.

A move of a class can go through the same blade: `Sword.Do(from, work)` is a cut from any side with its own damage, pace and stamina (`SwordWork`), one with `Beats` knocks a blade aside or disarms, and `Feint` calls a cut off. A kit that says `Fences` draws the sword as its own weapon.

### The Duelist

| | Sword drawn | In a parkour move | Bare hands |
|---|---|---|---|
| LT | Steer the blade, 25% faster, and parry a moment longer | Deflect | Hand parry |
| X | Swing from where the blade is | | Punch |
| Y | Lunge: a thrust from 2.6 m further off | | Front kick |
| B | Beat: knocks a guard aside. On someone open it disarms | | Take the weapon of someone open |
| RB | Step, with the blade still up | | Step |
| LB | Feint: shows a cut, then the blade is on the other side. In a swing it calls it off | | |
| RT | Step-in cut. Within 0.9 s of a block, parry or beat: riposte, twice as fast and 1.8 times the damage | Running slash | Draw the sword |

`DuelistKit.Rules` has the numbers, and the demo a slider for each under **Duelist**. The Fighter uses the sword as anyone does; what stands on these buttons is the Duelist's alone.

## Pole vaults

RT plants the staff and goes up `StaffFighterKit.VaultHeight` metres (3), toward the stick: from a stand, a run, a slide, an obstacle, a bar, a pole, a zip line or a wall climb. From a wall run it goes off the wall, from a ledge straight up and over. In the air it needs ground close under the feet, so vaults chain one into the next.
It leaves the body flying as after any jump, so ledges, walls and bars catch it. `VaultDistance` scales the speed forward, and `VaultFromMoves` turned off leaves only vaults from the ground; all three are in the demo's pause menu under Combat.
`StaffArms` draws a staff in the hands of anyone whose kit is an `IStaffUser`.

## Music

The other classes fight to `FightMusic`: war drums that build as the fight gets hard. It makes way for a Bard in combat stance.

The Bard's notes are real ones, written on a staff in the top right corner. Fighting notes are the root, third and fifth of the bar's chord (C, Am, F, G), and each song is a tune.
**L3** (Z) turns the buttons into an instrument, with or without an enemy near, and back. The first four notes of a song cast it: March 1 3 4 5, Anthem 3 3 4 5, Lullaby 3 3 5 3, Drums 1 5 1 5, from any note.

| | Pad | Keyboard |
|---|---|---|
| Notes | X Y B RB: steps 1 to 4 of the scale. With LB: 5 to 8 | A to K white keys from C, W E T Y U black |
| Flat, sharp | LT, RT held | The black keys |
| Octave | D-pad up, down | C, X |
| Notes, chords of the key, major, minor | D-pad left | V |
| Lute, flute, violin, harp, drum | D-pad right | B |
| Walk | Left stick | Arrow keys |

Key, scale, band and staff are in the demo's pause menu under Sound (`BardKit.Key`, `Band`, `ShowStaff`). `BandSounds` makes every note in code, in tune, `MusicKey` spells them and `StaffView` draws them; none of the three needs a Bard.

## Wrestling

Where you aim is what you grab: level for the torso, up for the head, down for the wrists, further down for the ankles. In the demo that part of them lights up (`demo/GrabGlow.cs`) while the grab would connect, from `GrapplerKit.Grabbable`.

| | X | Y | RB | LB | RT |
|---|---|---|---|---|---|
| Torso | Throw | Slam | Suplex | Spinebuster | Lift overhead |
| Head | Headbutt | Snapdown | Headlock takeover | Face into the table, rail or wall ahead | Ram ahead, into a wall |
| Wrists | Whip into walls and people | Arm drag, to their back | | Take the weapon | |
| Ankles | Giant swing, X again lets go | | | | |
| Overhead | Hurl | Slam | Powerbomb | | |
| On the ground | Punch | Elbow | Next position | Pull them up | Take the back |

Whoever you hold on their feet, or by the ankles, trails behind you as you walk. Flick the right stick to yank them that way; pushed slowly it still turns the camera. With a mouse, hold the middle button or Ctrl and flick.
Your Strength against their `Weight` sets how far and fast (`Hold.Haul`). A wall, a prop or another person in the way hurts and staggers them.

Holding LT on the torso leans on them, and what is ahead decides how (`Hold.Press.cs`, `Hold.Pressed`):
- A wall: held against it by the collar. X punches the body, Y slams.
- A drop of `Hold.EdgeDrop` or more: hung out over it. Let go of LT to pull them back, X or B drops them.
- Neither: a plain pin.
- From behind: a human shield. Blows from ahead land on them (`Combatant.Cover`). LT with their wrists in hand turns them into it.
- With RT held too: shaken. They drop their weapon first, then give up. A wall, a drop, low health, Charisma and `Hold.ShakeTime` all bear on how soon.

B lets go or stands up. Grabbing the ankles takes them off their feet and drags them.
Keep the button of a takedown held to go down with them: half guard, then side control, then full mount. When they buck you off you drop to half guard, and from there they get out.
No chokes and no joint locks: those are the Jiu-Jitsu Fighter's, below.

`ClassController.EscapeTime` sets how fast enemies get out: `Never` (for testing), `Slow`, `Normal` or `Fast`. It and the four stats are in the demo's pause menu.

## Jiu-Jitsu
Grabs by where you aim, as in wrestling, and holds with the same `Hold`. **RT held** is the lock or choke that fits where you are. It takes `Submission.Seconds`, longer against heavy people, and drains stamina; let go and you are back to the hold.

| | RT held | LB | X | Y | RB |
|---|---|---|---|---|---|
| Nobody held | Flying arm bar | Leg sweep | Push kick | Double leg, into full mount | Roll |
| Torso | Choke, from behind | | Hip throw, into side control | Drag down, from behind | To their back |
| Head | Guillotine | Neck twist | Headlock takeover | Snapdown | |
| Wrists | Arm twist | | | | To their back |
| Ankles | Heel hook | | Into half guard | | |
| Half guard | Knee bar | | Punch | Take the back | Next position |
| Side control | Shoulder lock, then arm bar | | Punch | Take the back | Next position |
| Full mount | Arm bar | Neck twist | Punch | Take the back | |
| Back control | Rear choke | Neck twist | Punch | | |

LT holds them down, B lets go or stands up. Grabbing someone who crawls or lies there mounts them. Breaking a limb leaves them alive and fighting; a choke or a neck twist ends it.

Each move stands alone, for a skill tree to hand out. A lock or choke is a `Submission`: data for its time, stamina, damage, where it goes on, its clips. Any kit with a `Hold` (`IHolds`) can use one:
`Hold.WhyNoLock(Submission.HeelHook)` says why not, `Hold.Lock(Submission.HeelHook)` puts it on, `Hold.Unlock()` takes it off, and `Snapped` or `Finished` tell how it ended. The rest are a method of `JiuJitsuKit` each, with their own cost, cooldown, label and reason.

## Gunslinger

The pistol is `ParkourWeapons`' own, so the shot circle, getting used to it, reloading and the dot when lying still all hold.

| Button | Move | |
|---|---|---|
| RT | Shoot | In any move |
| LT | Aim, slow time | Held in a slide, dive, roll, lunge, vault or the air, time slows while the focus lasts. Hits give 6% of it back |
| B | Dive | The way the stick points, or ahead. Backward lands on the back. Ends prone |
| Y | Fan the hammer | 6 fast shots, in a circle 2.2 times as wide. Goes on through a dive |
| X | Pistol-whip | |
| RB | Dodge roll, slide at a sprint | |
| LB | Reload | |

Each move in `GunslingerKit` keeps its own state, cooldown and reasons under its own heading. They share only the pistol. `ParkourMotor.Dive` is the leap itself, for any class. Slow motion needs `Time` set to the game's `SlowMotion`; an enemy has none, so it never slows the player's. Focus and dive speed are in the demo's pause menu, under Gunslinger.

## Being held and thrown

`Combatant.HeldPose` and `HeldPoseWeight` say where the model of someone being held goes, `HeldClip` how it lies, `Floored` how long they stay down and `FaceDown` which way up.
`Lean` tips the model as they are dragged and yanked: put its transform through `Leaning`.
`demo/CombatDummy.cs` shows how to follow them.

## Weight

One number per class, the last in its `Definition`. 1 changes nothing.

| | Weight | Up to speed | Skids on after letting go of a run | Hit by a heavy blow, moves | Any hit | 4 m drop |
|---|---|---|---|---|---|---|
| Rogue | 0.7 | 0.12 s | 0.4 m | 1.4 m | Flinches 0.2 s, losing a wind-up | No pause |
| Weight 1 | 1 | 0.22 s | 0.8 m | 0.95 m | | No pause |
| Fighter | 1.2 | 0.28 s | 1.1 m | 0.8 m | Ignores short stuns | Lands in a roll |
| Grappler | 1.5 | 0.45 s | 1.4 m | 0.6 m | Ignores short stuns | Rooted 0.3 s |

Knockback is multiplied by the attacker's weight and divided by the target's. Stuns are divided by weight. The rules are in `CombatRules.StunOn`,
`Combatant.Take`, and `Grip` and `FeelLanding` in `ClassController`. The motor's own skids and push-offs
last longer with weight too. In combat there are no skids, only `Grip`. Weight doesn't change top speed, jumps or air control.

A class's stamina (attacks, dodges, guarding) is separate from the motor's `Stamina` (sprinting and hard moves).
Nothing is refused for lack of it. Worn out, dodges go half as far and wind-ups take 30% longer until 30% of it is back.
Dodging a blow in that state makes the player's `MostStamina` 0.5 longer, up to 5 a fight and 150 in all. `StaminaCap` limits how much of it can be had.

## The weight of a blow

Kits write their strikes quick. `CombatTempo.Apply` makes them slower as `Striker` begins them, for players and enemies alike:

| At `Weight` 1.5 | Wind-up | Recovery |
|---|---|---|
| Any blow | +0.18 s | x1.375, +0.18 s |
| Fighter's light attack | 0.25 s | 0.40 s |
| Fighter's heavy attack | 0.44 s | 0.65 s |
| Sword (`Sword.WindUpTime` and the rest) | 0.36 s, then a swing of 0.28 s | 0.55 s |

- **Combat weight** in the pause menu goes from 0, as written, to 2.5.
- Agility 20 saves a fifth and agility 1 costs a tenth. Strength changes a sword's pace by at most a tenth.
- The body goes 0.25 m into a light blow and 0.5 m into a heavy one. Hitting nothing costs 30% more recovery.
- For the last 40% of a wind-up, a locked-on player and every enemy turn at 3 rad/s at most. Free look stays free.
- Blows timed by a flight or a step (`Strike.Timed`, which `Moving` implies) are left alone.
- Count the time between blows with `InTempo(dt)`, so that strings are as easy to keep up at any weight.

## The context button

LB does something of its own when there is something to do, and the pad on screen says what. Otherwise it is the class's button as before.
In order: finish or spare someone who is off balance, the class's own move, kick the furniture in front of you while locked on.

| Class | When | LB |
|---|---|---|
| Fighter | A blow just stopped / someone down | Riposte / stomp |
| Boxer | Just dodged / someone against a wall | Counter hook / body flurry |
| Monk | Wall run / just parried | Springing kick / palm |
| Taekwondo | Wall run / just stepped | Spinning heel / back kick |
| Brawler | Someone against a wall / in a slide | Head slam / leg grab |
| Grappler | Someone behind you / someone down | Standing switch / take the back |
| Duelist | Just parried an armed foe / someone down | Disarm / point at the throat, and they give up |
| Gymnast | Side aerial / on a bar | Tuck (hold) / flyaway kick |
| Ranger | On a line / just rolled | One-handed shot / snap shot |
| Rogue | Someone behind you / on a ledge | Reverse stab / pull them down |

A kit adds its own in `ClassKit.ContextFor(Situation, foe)`. A mix asks its front class first. `tests/context_test.tscn` covers it.

## Balance, and the end of a fight

An enemy that loses its balance reels for 2.5 s. Tap LB to finish it: the head into a wall behind it, off a drop, a stool or bottle over the head, a stomp on
the floor, or the class's own blow (`ClassKit.FinishingBlow`). Hold LB for 0.35 s and it gives up and stays out of it for a minute. Neither gives health or stamina.

- **Tough** enemies (`Combatant.Tough`: Shieldbearer, Swordsman, Heavy and the tavern's landlord) can't be killed by ordinary blows. One that would have done it breaks their balance instead.
- **Blocking** costs 60% of a blow's poise, and none grows back while the guard is up. At nothing the guard breaks. After 2 s without being hit, balance comes back at 12 a second.
- **Pushed** into someone else, both lose 35 poise, and hard enough both go down.
- **Kicked** furniture takes the legs. Heavy pieces only slide.
- A **feint** costs 8 stamina.

`tests/strategy_test.tscn` covers this and the kinds of enemy. With `-- --part=2` it stages 160 fights and prints how often each approach wins, for balancing.

## Dodges

`DodgeRules` has the metres and seconds of each, the same at any agility: a combat roll 1.9 m in 0.75 s, a slip 0.6 m, a step 0.9 to 1 m, the Rogue's dash 1.6 m. Landing rolls are as they were.

With the stick pushed less than half way the feet stay where they are, and what the body does beats one kind of blow, for a quarter of a second:

| Stick | Move | Gets out of the way of |
|---|---|---|
| Middle | Duck | Hooks, round kicks, sideways cuts, anything at the head |
| A little aside or back | Lean | Straight punches and kicks, thrusts, cuts from above |
| A little toward them | Lift a leg | Sweeps and anything at the legs |

It costs 6 stamina, and a blow of your own can follow 0.15 s into it. Enemies do it too. The Boxer's slip and the Capoeirista's low turn stay as they are.
`Strike.Height` and `Strike.Round` say which kind a blow is. `tests/tempo_test.tscn` covers this and the weight of blows.

## Stats

`Combatant.Stats` holds strength, endurance, wisdom, charisma, intellect and willpower, 1 to 20 like agility (which does for dexterity) — seven stats in all. 8 is normal and
changes nothing. Read one with `Self.Stats.Strength` or `Self.Stats[Stat.Strength]`; `CharacterStats.Scale(rating, at1, at20)` turns one
into a multiplier. A class doesn't set them, so they stay when it changes.

## Using it in your own controller

Give the player a `Combatant` and a `Striker` (its `Fighter` is that combatant), then a `ClassController` with `Motor`, `Self`, `Striker` and
`Weapons` set. Each physics frame call `Classes.Tick(dt, wishDir)` just before `Motor.Step`, multiply your walking speed by `MoveScale`
and your ground acceleration by `Grip`, add `Self.Push` to the velocity, and jump on `step.Jump` only when `BlocksJump` is false. Put the player on `Combatant.FighterLayer`, and opponents on that layer only,
because the motor climbs whatever is on layer 1. `demo/DemoPlayer.cs` is a full example. `Classes.Use(new RogueKit())` picks a class; `Use(null)` is plain parkour.

A new class is one file that extends `ClassKit`: its `Definition` (with a `Shirt` color, so it can be told apart), its `Actions`, a `Label` for each button, the same for its `Sheet`, and `Tick`. `FighterKit` is the simplest to copy.

## Skills to mix

Every button of every class is a skill of its own, and any of them can go on any button: pause menu > Skills. `skills/` holds it.

- A `Skill` is one button of one class. `SkillBook.Of(kit)` reads them from the kit's `Sheet`, so a new class is mixable once it is a kit. It needs only its name in `SkillBook.Types`, the class types the page (and later the skill tree) is grouped by.
- `Skill.Requires` is for a skill tree to fill in, from `SkillBook.Prerequisites`. Nothing reads it yet.
- A `Loadout` says which skill is on which button. It begins as a class, which gives the body: speed, health, weight, parkour moves. `loadout.Kit(make)` is that class's own kit while nothing is changed, and otherwise a `MixKit`.
- A `MixKit` runs each class that has a skill on the pad as a whole, with its own mana, arrows, stance and weapon, and lets it hear only its own buttons. The weapon in hand is that of whoever acted last: a Duelist's sword comes out with the first press of a sword skill, and goes away as another class acts.
- When a skill opens up more buttons (a drawn bow's arrow, a hold's throws, a palette, a list to pick from), its class has those buttons until it ends. It says which in `TakesOver`, or lends them all with `HandsFull`.
- Mixed skills sit on the pad's buttons, so they follow what the player changed on the Buttons page.

To keep a kit mixable, ask `Pressed`, `Held` and `JustPressed` with its own action names and never `Input`, hand the weapons module `InputOf(action)`, look for a kit with `Kit.As<T>()` rather than `Kit is T` (`Kit.InHand` is the one whose weapon is out), and override `TakesOver` for buttons that mean something else for a while.

`tests/mix_test.tscn` plays mixes (`-- --part=fuzz --seed=N` mashes random ones), and `-- --mixed` runs `class_test`, `all_classes_test`, `grappling_test`, `jiu_jitsu_test`, `duelist_test`, `stick_fighter_test` and `no_enemy_test` on classes whose skills have changed buttons.

## Training dummies
In debug mode a labelled row stands ready: someone still, a guard high, low and aside, a swordsman who only attacks, one who only guards, a hammer, a staff, sticks, a shield, a pistol, and classes that fight back. **Enemies** in the pause menu picks one to have to yourself, how eager they are, and whether the swordsmen parry. `tests/training_test.tscn` covers them.

- **Reading a blow:** a swordsman sees which side a cut comes from 60% of the time (`SwordDrill.Reads`), and 15% when it was feinted from another (`Fooled`). Otherwise the guard goes to the wrong side.
- **Sway:** a held weapon is never quite still: about 1 cm, more when heavy or its owner is tired (`HandSway`).

## Enemies with classes

`enemies/` lets a class run without a player. Give a `ClassController` a `Pad = new VirtualPad()` and it reads that instead of `Input`, so
every kit works for it as it is. An `EnemyBrain` presses the buttons: a small behavior tree that notices, chases, circles,
attacks, blocks, dodges, searches and goes home. Each frame call `Brain.Tick(dt)`, then move by `Brain.Wish` and turn to `Brain.Face`; one
`Squad.Tick(dt)` hands out the turns. `demo/ClassEnemy.cs` is a full example, body included.

- `EnemyPlaybook` has one entry per class: how far off it stands and its attacks as buttons, such as `"X X Y"` or `"LT*0.9 LT+RT"`. A new class without one fights as the Generalist does.
- `EnemyTuning` has every switch and slider, and changes count at once.
- `EnemyType.All` has the kinds that need a plan: a class with other numbers and habits. Give `ClassEnemy.Kind` its name. All the numbers are in that list.

  | Kind | Class | Strong against | Weak to |
  |---|---|---|---|
  | Shieldbearer | Shieldbearer | Blows from the front | A kick at the shield, the flank |
  | Swordsman | Duelist | The same cut again | A feint, a new angle each time |
  | Heavy | Brawler | Blows to the body | The legs |
  | Archer | Ranger | Anyone in the open. Runs from anyone slower | Cover, closing in fast |
- Any enemy is likelier to stop the third of the same blow in a row, and more so each time. *Learn blows you repeat* switches it off, *Tough ones only fall off balance* the toughness.
- `EnemyMind` joins on the reusable AI base in [`addons/agent_ai`](../agent_ai/README.md), which this addon needs. Its numbers are at the top of the file. Switch it off with `EnemyTuning.Mind`, or one part of it with `Squad.Mind.Group.Switches`:
  - **Senses:** running can be heard from 9 m, through walls and from behind. They turn and go to look, but only sight or a blow makes them attack. Rangers and Gunslingers see better, Rogues and Trappers hear better.
  - **Wary:** for 12 seconds after a fight they notice sooner.
  - **Habits:** use one unarmed or kicking blow for half your attacks, five times or more, and they stop it 1.6 times as often. Clever classes catch on sooner. It fades between fights.
  - **Grudges:** they turn sooner on whoever has hurt them most, when there are several to choose from.
  - **Lines** such as "What was that?" show with *Show what they think*.
  - It doesn't decide who attacks: the turns are the squad's, as before. The base's roles, needs, unlocks, toying, human flaws and movement copying aren't used here yet.
- For allies, give the squad a `Leader`, an `AllyTuning` and a `Focus`, which says whom the leader is fighting, and put their `Combatant` on the leader's `Team` with `Leader` set, so that they look and shoot past them. They follow, and choose whom to fight by `AllyTuning.Target`. `demo/ClassAlly.cs` is the example.
- They steer round walls and hop over low things, but don't climb or plan a route. Fighters and Rogues don't throw knives, and Grapplers, Jiu-Jitsu Fighters and Brawlers strike and charge but don't grab. A Brawler picks up a prop it is standing by, then swings, smashes or throws it.

## Module contract

Graph rules: [../../MODULES.md](../../MODULES.md). This is the top of the
graph — the only module allowed to reference three others — so it is also
where boundary discipline matters most.

- **Purpose:** the 25 classes and everything combat-shaped around them:
  kits, lock-on, holds/grappling, enemies and allies, fight music, props
  in fights. If it needs to know both movement and weapons, it lives here.
- **Entry points:** `ClassController` (Node, on the character; lock-on,
  stance, class switching), `ClassKit` (base class for kits — a new class
  is a kit subclass + pad layout), `Combatant`, `CharacterStats`
  (Resource; Agility/Strength/Endurance/Wisdom/Charisma/Intellect/
  Willpower, 1–20, 8 normal), `CombatTempo`/`DodgeRules` (wind-up and
  dodge-cancel rules), `EnemyBrain`/`EnemySquad`/`Ally`, `FightMusic`,
  `IHolds` for grappling kits.
- **May reference:** parkour_movement, parkour_weapons, agent_ai
  (through the `EnemyMind` adapter only — game code stays out of
  agent_ai itself).
- **Forbidden:** `WeaponCrafting`, `BuildingModule`, `CaptureTool`, any
  `demo/` type. Crafted weapons arrive as `MadeWeapon` from
  parkour_weapons; buildings arrive as geometry/markers from the host.
- **Test:**
  ```sh
  godot --headless --fixed-fps 60 --path . res://tests/class_test.tscn
  godot --headless --fixed-fps 60 --path . res://tests/all_classes_test.tscn
  godot --headless --fixed-fps 60 --path . res://tests/enemy_test.tscn
  godot --headless --fixed-fps 60 --path . res://tests/ally_test.tscn
  godot --headless --fixed-fps 60 --path . res://tests/grappling_test.tscn
  godot --headless --fixed-fps 60 --path . res://tests/jiu_jitsu_test.tscn
  godot --headless --fixed-fps 60 --path . res://tests/no_enemy_test.tscn
  ```
  (`-- --class=<Name>` narrows all_classes/no_enemy to one class.)
- **Changing:** interface-first — a new class verb starts in `ClassKit`/
  `Combatant` events, then the kit, then demo/menu wiring. Combat timing
  numbers (`CombatTempo`, `DodgeRules`) list old -> new in the PR.
