# Branch audit — 2026-12-25

Audit only: **nothing was deleted.** Deletions are Mike's call.

Method: every remote branch vs `origin/main` (`8fa71ec`, after PR #25 merged) — last commit date, ahead/behind, ancestry, and `git cherry` patch-equivalence (snapshot pushes diverge from main even when their content merged, so ancestry alone lies). Open PRs at audit time: none.

## Summary: 77 remote branches

- **74 fully merged into main** (0 ahead) — delete-safe, nothing lost.
- **1 patch-equivalent** (divergent history, content already in main) — delete-safe.
- **2 with unique unmerged work** — keep/review, named below.

## Unique unmerged work — do not delete without a decision

### `claude/project-thread-hqh2hl` — REVIEW
- Last commit 2026-12-26, +2/-19 vs main, 2 unique commit(s), 1 file(s) differ from merge-base.
- Unique: "Add backlog with the planned sports addon"
- Unique: "Sports addon: record Mike's scope decisions"
- Content: `docs/backlog.md` (+65 lines) — planned sports addon + Mike's scope decisions. Deleting loses that backlog doc; merging/cherry-picking keeps it.

### `claude/sorcerer-wall-run-test` — REVIEW
- Last commit 2026-12-25, +1/-33 vs main, 1 unique commit(s), 1 file(s) differ from merge-base.
- Unique: "Test the Sorcerer's wall run charge over the whole run"
- Content: `tests/AllClassesTest.cs` (+5/-4) — Sorcerer wall-run charge checked over the whole run. Deleting loses that test change; feature PR #25 has since merged touching all-classes tests, so re-check against current main before landing.

## Patch-equivalent — delete-safe

| Branch | Last commit | Ahead/behind | Verdict | Reason |
|---|---|---|---|---|
| `claude/project-thread-vtnui5` | 2026-12-23 | +1/-351 | delete | all patches already in main (git cherry: 0 unique) |

## Fully merged — delete-safe

| Branch | Last commit | Behind | Verdict | Reason |
|---|---|---|---|---|
| `claude/project-thread-jng0qk` | 2026-12-26 | 12 | delete | tip is an ancestor of main; nothing unique |
| `feat/luchador-dive-windup-weapon-anims` | 2026-12-25 | 1 | delete | tip is an ancestor of main; nothing unique |
| `claude/dive-and-menu-tests` | 2026-12-25 | 33 | delete | tip is an ancestor of main; nothing unique |
| `claude/project-thread-gsnyhb` | 2026-12-25 | 32 | delete | tip is an ancestor of main; nothing unique |
| `claude/project-thread-qmrxbu` | 2026-12-25 | 38 | delete | tip is an ancestor of main; nothing unique |
| `claude/project-thread-vs2rfu` | 2026-12-25 | 22 | delete | tip is an ancestor of main; nothing unique |
| `feat/diegetic-test-yard` | 2026-12-25 | 7 | delete | tip is an ancestor of main; nothing unique |
| `feat/module-contracts` | 2026-12-25 | 7 | delete | tip is an ancestor of main; nothing unique |
| `feat/perf-profile` | 2026-12-25 | 7 | delete | tip is an ancestor of main; nothing unique |
| `claude/all-classes` | 2026-12-24 | 293 | delete | tip is an ancestor of main; nothing unique |
| `claude/allies` | 2026-12-24 | 152 | delete | tip is an ancestor of main; nothing unique |
| `claude/back-button-camera` | 2026-12-24 | 289 | delete | tip is an ancestor of main; nothing unique |
| `claude/bard-music` | 2026-12-24 | 249 | delete | tip is an ancestor of main; nothing unique |
| `claude/body-part-health` | 2026-12-24 | 277 | delete | tip is an ancestor of main; nothing unique |
| `claude/brawler` | 2026-12-24 | 209 | delete | tip is an ancestor of main; nothing unique |
| `claude/brawler-slide-grab` | 2026-12-24 | 93 | delete | tip is an ancestor of main; nothing unique |
| `claude/button-remapping` | 2026-12-24 | 163 | delete | tip is an ancestor of main; nothing unique |
| `claude/called-shots` | 2026-12-24 | 65 | delete | tip is an ancestor of main; nothing unique |
| `claude/capoeirista` | 2026-12-24 | 118 | delete | tip is an ancestor of main; nothing unique |
| `claude/class-shirts` | 2026-12-24 | 292 | delete | tip is an ancestor of main; nothing unique |
| `claude/duelist` | 2026-12-24 | 236 | delete | tip is an ancestor of main; nothing unique |
| `claude/duelist-test-fix` | 2026-12-24 | 100 | delete | tip is an ancestor of main; nothing unique |
| `claude/enemy-ai` | 2026-12-24 | 266 | delete | tip is an ancestor of main; nothing unique |
| `claude/feel-combat-climb` | 2026-12-24 | 317 | delete | tip is an ancestor of main; nothing unique |
| `claude/grab-break-props` | 2026-12-24 | 218 | delete | tip is an ancestor of main; nothing unique |
| `claude/grappler-jerk` | 2026-12-24 | 271 | delete | tip is an ancestor of main; nothing unique |
| `claude/grappling-bodyparts` | 2026-12-24 | 330 | delete | tip is an ancestor of main; nothing unique |
| `claude/gunslinger` | 2026-12-24 | 230 | delete | tip is an ancestor of main; nothing unique |
| `claude/gymnastics` | 2026-12-24 | 138 | delete | tip is an ancestor of main; nothing unique |
| `claude/hit-impact` | 2026-12-24 | 239 | delete | tip is an ancestor of main; nothing unique |
| `claude/jiu-jitsu` | 2026-12-24 | 170 | delete | tip is an ancestor of main; nothing unique |
| `claude/kori-coat` | 2026-12-24 | 226 | delete | tip is an ancestor of main; nothing unique |
| `claude/kori-player` | 2026-12-24 | 242 | delete | tip is an ancestor of main; nothing unique |
| `claude/luchador` | 2026-12-24 | 102 | delete | tip is an ancestor of main; nothing unique |
| `claude/mix-skills` | 2026-12-24 | 53 | delete | tip is an ancestor of main; nothing unique |
| `claude/movement-notes` | 2026-12-24 | 338 | delete | tip is an ancestor of main; nothing unique |
| `claude/no-enemy-moves` | 2026-12-24 | 259 | delete | tip is an ancestor of main; nothing unique |
| `claude/pause-menu-groups` | 2026-12-24 | 292 | delete | tip is an ancestor of main; nothing unique |
| `claude/project-thread-bpfo0o` | 2026-12-24 | 358 | delete | tip is an ancestor of main; nothing unique |
| `claude/project-thread-ltzav5` | 2026-12-24 | 184 | delete | tip is an ancestor of main; nothing unique |
| `claude/project-thread-qqdvdg` | 2026-12-24 | 346 | delete | tip is an ancestor of main; nothing unique |
| `claude/project-thread-u0n6x1` | 2026-12-24 | 351 | delete | tip is an ancestor of main; nothing unique |
| `claude/shieldbearer` | 2026-12-24 | 112 | delete | tip is an ancestor of main; nothing unique |
| `claude/smoke-in-one-go` | 2026-12-24 | 328 | delete | tip is an ancestor of main; nothing unique |
| `claude/spin-kicks-boxer` | 2026-12-24 | 129 | delete | tip is an ancestor of main; nothing unique |
| `claude/staff-fighter` | 2026-12-24 | 107 | delete | tip is an ancestor of main; nothing unique |
| `claude/stick-fighter` | 2026-12-24 | 81 | delete | tip is an ancestor of main; nothing unique |
| `claude/stuck-lean` | 2026-12-24 | 90 | delete | tip is an ancestor of main; nothing unique |
| `claude/sword-fighting` | 2026-12-24 | 282 | delete | tip is an ancestor of main; nothing unique |
| `claude/tavern-campaign` | 2026-12-24 | 199 | delete | tip is an ancestor of main; nothing unique |
| `claude/tavern-checks` | 2026-12-24 | 97 | delete | tip is an ancestor of main; nothing unique |
| `claude/wall-grab-delay` | 2026-12-24 | 256 | delete | tip is an ancestor of main; nothing unique |
| `claude/weapon-crafting-menu` | 2026-12-24 | 322 | delete | tip is an ancestor of main; nothing unique |
| `claude/weapon-grouping` | 2026-12-24 | 342 | delete | tip is an ancestor of main; nothing unique |
| `feat/building-props-reader` | 2026-12-24 | 88 | delete | tip is an ancestor of main; nothing unique |
| `feat/soul-reaver-cadence-perf` | 2026-12-24 | 88 | delete | tip is an ancestor of main; nothing unique |
| `claude/balance-swing-crouch` | 2026-12-23 | 376 | delete | tip is an ancestor of main; nothing unique |
| `claude/controls-and-drop` | 2026-12-23 | 372 | delete | tip is an ancestor of main; nothing unique |
| `claude/course-and-flow` | 2026-12-23 | 371 | delete | tip is an ancestor of main; nothing unique |
| `claude/feet-starts-aim` | 2026-12-23 | 368 | delete | tip is an ancestor of main; nothing unique |
| `claude/ledge-grab` | 2026-12-23 | 379 | delete | tip is an ancestor of main; nothing unique |
| `claude/motion-smoothing` | 2026-12-23 | 373 | delete | tip is an ancestor of main; nothing unique |
| `claude/poses-hints` | 2026-12-23 | 363 | delete | tip is an ancestor of main; nothing unique |
| `claude/prone-pause-magic` | 2026-12-23 | 374 | delete | tip is an ancestor of main; nothing unique |
| `claude/skid-turn` | 2026-12-23 | 369 | delete | tip is an ancestor of main; nothing unique |
| `claude/stamina-sound-look` | 2026-12-23 | 367 | delete | tip is an ancestor of main; nothing unique |
| `claude/wall-flips` | 2026-12-23 | 378 | delete | tip is an ancestor of main; nothing unique |
| `claude/wall-stop` | 2026-12-23 | 370 | delete | tip is an ancestor of main; nothing unique |
| `claude/capture-tool` | 2026-12-22 | 382 | delete | tip is an ancestor of main; nothing unique |
| `claude/gamepad-realism` | 2026-12-22 | 381 | delete | tip is an ancestor of main; nothing unique |
| `claude/soldier-animations` | 2026-12-22 | 388 | delete | tip is an ancestor of main; nothing unique |
| `claude/wallrun-slide` | 2026-12-22 | 387 | delete | tip is an ancestor of main; nothing unique |
| `claude/parkour-agility-module` | 2026-12-14 | 390 | delete | tip is an ancestor of main; nothing unique |
| `claude/parkour-demo` | 2026-12-14 | 389 | delete | tip is an ancestor of main; nothing unique |

## Recommendation

1. Delete the 75 delete-safe branches in one pass (GitHub branch list, or `git push origin --delete <branch>` per branch) — repo goes from 77 branches to 2.
2. Decide the 2 review branches above: merge/cherry-pick the backlog doc and the Sorcerer test, or delete knowing exactly what is lost (named above).
3. Going forward: delete branch on merge (repo setting) keeps this from regrowing; the `feat/ci-export-budgets` branch is already gone post-merge, so part of the workflow does this today.
