# Timing cadence: a slower range, a fast top end

The agility speed curve is reshaped nonlinearly. The low-to-mid range is compressed and slow,
in the mould of *Legacy of Kain: Soul Reaver* — moves are committed, readable, and take a beat —
while high agility stays very fast. Scaling the whole range down uniformly would slow the top end
too, and then high agility would have no point. So the curve is shallow below rating 12 and steep
above it: **speed lives at high agility.**

Two design rules sit behind the numbers:

1. **Mid-range slowed, top end preserved.** Rating 8 (normal) lands at Soul Reaver cadence;
   ratings 17–20 are as fast as they were before this change.
2. **Speed is a playstyle, not a mandate.** See the dedicated section below; it is a testable
   constraint on all future tuning, not a slogan.

## The curve

Anchors, piecewise-linear between them (`AgilityTable.Curve`):

| Rating | ManeuverTime | MoveSpeed | SprintSpeed |
|---|---|---|---|
| 1 | ×1.45 | ×0.72 | ×1.38 |
| 4 | ×1.32 | ×0.81 | ×1.40 |
| 8 | ×1.18 | ×0.92 | ×1.42 |
| 12 | ×0.95 | ×1.05 | ×1.38 |
| 16 | ×0.70 | ×1.20 | ×1.32 |
| 20 | ×0.52 | ×1.36 | ×1.27 |

The sprint multiplier peaks mid-range and eases off as base pace rises, so total sprint keeps
climbing with rating but the top end stays human.

## Old vs new

Demo base run 5.5 m/s; mantle base 0.45 s, landing roll 0.60 s, ledge climb 1.10 s. All values
are exact from the table formulas, rounded to two decimals.

| Rating | ManeuverTime old → new | Run m/s old → new | Sprint m/s old → new | Mantle s old → new | Roll s old → new | Ledge climb s old → new |
|---|---|---|---|---|---|---|
| 1 | 1.28 → 1.45 | 4.35 → 3.96 | 6.21 → 5.46 | 0.58 → 0.65 | 0.77 → 0.87 | 1.41 → 1.60 |
| 4 | 1.16 → 1.32 | 4.84 → 4.43 | 7.07 → 6.19 | 0.52 → 0.59 | 0.70 → 0.79 | 1.28 → 1.45 |
| 8 | 1.00 → 1.18 | 5.50 → 5.06 | 8.25 → 7.19 | 0.45 → 0.53 | 0.60 → 0.71 | 1.10 → 1.30 |
| 12 | 0.84 → 0.95 | 6.16 → 5.78 | 8.77 → 7.97 | 0.38 → 0.43 | 0.50 → 0.57 | 0.92 → 1.05 |
| 16 | 0.68 → 0.70 | 6.82 → 6.60 | 9.19 → 8.71 | 0.31 → 0.32 | 0.41 → 0.42 | 0.75 → 0.77 |
| 20 | 0.52 → 0.52 | 7.48 → 7.48 | 9.51 → 9.50 | 0.23 → 0.23 | 0.31 → 0.31 | 0.57 → 0.57 |

Plainly: maneuver durations at rating 8 are **18% longer**, run pace 8% lower, sprint 13% lower.
Rating 12 durations are 13% longer than before. By rating 16 the difference is 3%, and rating 20
is unchanged. Mid-range slowed roughly 15–18%; top end preserved.

## What did not change

- **Input forgiveness.** Coyote time (`LateJumpTime`, 0.12 s) and the press buffer
  (`EarlyPressTime`, 0.15 s) are untouched. Soul Reaver feels responsive because input is read
  early and the *body* commits; slowing the body while keeping the buffer is the whole trick.
- **The dash.** Dash duration and distance are excluded from cadence (`BurstDuration`): a burst
  stays a burst (14 m/s) at every rating that has one, so dash gaps and stations keep their shape.
- **Slide time and wall-run time.** These durations *grow* with rating (slide 0.70–1.09 s,
  wall run 0.8–1.7 s) and already read correctly under a slower mid-range: they are endurance
  rewards, not cadence. Unchanged.
- **Unlock ratings, heights, grip, dash cooldown, air control.** Unchanged; only the three speed
  columns moved.
- **Host dials.** `CadenceScale` and `PaceScale` on the motor (Timing group) multiply durations
  and ground pace on top of the curve, both 1.0 by default. They are tuning dials for a host
  game, not an old-timing restore; the curve is the shipped cadence.

Shimmy, pipe and pole-climb speeds divide by ManeuverTime, so they slow with the curve; weapon
swings go through `ScaleDuration`, so swing cadence follows the curve too.

## Speed as playstyle, not mandate

> **Rule:** no content, timer, jump distance, or enemy tuning may require sprint or high agility
> to complete. Rating-8 Soul Reaver cadence must be fully viable solo. High agility is
> expression and reward, never a gate.

Testable form, for any future tuning change:

- Every required jump, gap and climb is clearable at rating 8 without sprint.
- Every timer (if any are ever added) is beatable at rating 8 with margin; speed only improves
  the grade.
- Enemy speed, reaction and damage are tuned against rating 8; a faster player wins cleaner,
  not at all-vs-not-at-all.
- If a change makes slow play worse rather than fast play better, it is the wrong change.

Tradeoffs that already price speed in this repo, so going fast is a choice with a cost:

- **Stamina.** Sprinting and hard moves drain it; winded, the sprint fades. It is forgiving by
  design — it never refuses or fails a move — so stamina prices speed without gating it.
- **Crash and brace.** Sprinting, dashing or sliding into a wall is a crash; at a run the body
  braces and stops. Speed literally hurts if aimed badly.
- **Noise.** `MoveSounds.Played` already emits name and position "for noise that enemies could
  hear"; detection tuning on top of it is future work, but the hook exists.
- **Grip.** Ledge grip is 10 s at rating 8 and 139 s at 20 — high agility hangs forever, normal
  agility must keep moving or commit.
- **Clumsiness.** Below rating 8, clumsiness runs to 100% at rating 1; the slow end is not just
  slow, it is unreliable, which is what makes climbing the curve feel earned.

One honest flag: longer maneuver and recovery durations at rating 8 also mean longer exposure
windows in a fight. That is the intended commitment, and input forgiveness is unchanged, but if
playtesting shows normal rating being *punished* rather than *committed*, the fix is shorter
enemy punish windows, not a faster curve.

**Co-op note (the Warframe lesson).** Sustained top speed stays ~9.5 m/s with 14 m/s dash bursts,
so the gap between a rating-8 and a rating-20 teammate is bounded — but bounded is not zero, and
a slower teammate must not become a spectator. Catch-up teleport-to-party or extraction-wait
mechanics are backlog for if co-op happens; not implemented here.

## Speed as playstyle, per class type

Rogue is the obvious core-speed class. Every other class converts speed into something else;
none of them requires high agility to function. Speed is one conversion among several.

| Conversion | Classes | What speed buys |
|---|---|---|
| Sustained traversal | Rogue | Stealth routes, escape, scouting ahead and back |
| Momentum → damage | Brawler, Fighter (charge), Luchador (aerial) | Approach speed becomes hit weight |
| Closing → grab | Grappler, JiuJitsu | Reaction and capture: arrive before they set |
| Tempo / footwork | Boxer, Duelist (riposte), Taekwondo (kick velocity), Capoeirista (rhythm), Monk (burst) | Rate of exchange, not distance covered |
| Repositioning | Gunslinger (draw, reload on the move), Ranger (kite, scout), Trapper (bait and retreat) | Angles and range control |
| Setup speed | Tinkerer (deploy, repair), Cartomancer (draw rate) | The kit comes online faster |
| Instant-cast tempo | Sorcerer | Casts land now, paid for in mana burn |
| Party speed | Bard (tempo buff, march), Wizard (knowledge makes the party faster; personal speed low) | Everyone else moves better |
| Anti-speed anchor | Shieldbearer (short rush, body-block), Wizard (preparation) | Speed is what they deny, or replace with planning |

This is a framing table for future kit tuning, not a redesign of any kit.

## How this compares with other games

**Proposed numbers vs measured frame data:** the numbers for this project above are exact from
its formulas. The other games' figures below are *proposed reference bands* — qualitative
characterisations from how those games play, with round-number duration ranges offered as design
targets. They are **not** measured frame data, and no frame-by-frame capture was done. Treat the
ranges as "about this committed", not as facts about those games.

| Game | Cadence character | Typical committed move (proposed band) | What to take from it |
|---|---|---|---|
| Classic Tomb Raider | Slowest here; grid-measured, every jump planned | ~0.8–1.2 s per jump/climb beat | Commitment as tension; too slow for rating 8, right for rating 1–4 |
| Soul Reaver | Responsive input, committed body; glide and hang time | ~0.5–0.7 s mantle/roll beats, long air time | The rating-8 target: this curve's anchor |
| Prince of Persia: Sands of Time | Fluid but weighty; wall-runs read as sentences | ~0.4–0.6 s beats, chained | Chaining without frantic pace; close to rating 10–12 here |
| Assassin's Creed | Fast traversal, low commitment, forgiving | ~0.3–0.5 s beats, auto-chained | What rating 16+ should feel like, minus the automation |
| Mirror's Edge | Speed is the mechanic; momentum is health | Continuous, beats under ~0.4 s | The top end's spirit; also the cautionary tale for speed-as-mandate |
| Dark Souls | Deliberate combat commitment, punish windows | ~0.6–1.0 s swings and rolls | Recovery as risk; the exposure flag above |
| Devil May Cry | Cancel-heavy, expression through speed | ~0.2–0.4 s beats, cancellable | Rating 20 expression: speed as style, graded not gated |
| Zelda: Ocarina of Time | Unhurried, readable, low traversal pressure | ~0.5–0.8 s beats | Proof a whole game works at rating-8 pace |

The through-line: games remembered for feel separate *input responsiveness* (fast, forgiving)
from *body commitment* (slow, readable), and the ones that make speed mandatory (Mirror's Edge
by design, Warframe co-op by accident) are exactly what the playstyle rule guards against.

## Judging it in a run

At rating 8: mantle, landing roll and ledge climb should feel like decisions, sprint should feel
like effort (7.19 m/s, stamina-priced), and nothing should feel unresponsive — inputs still land
inside the buffer. At rating 20: mantle 0.34 s, sprint 9.50 m/s, dash unchanged — it should feel
like a different animal, because that contrast is the reward. If rating 8 feels sluggish rather
than deliberate, the dial to turn is the rating-8 ManeuverTime anchor (1.18), not the whole curve.
