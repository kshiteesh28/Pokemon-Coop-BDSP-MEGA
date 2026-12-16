# New World Post-League Feature — Design, Implementation Plan & Premortem

**Scope (MVP):** Post-Elite Four co-op New World unlock tied to the 6 Kanto/Johto Legendaries (**Articuno, Zapdos, Moltres, Raikou, Entei, Suicune**), personalized Professor Rowan briefing, 6 Sinnoh departure Guide NPCs with a 3-beat movement animation, and a playable New World map populated with existing Pokémon, a working Pokémon Center, hub NPCs, and tall grass.

---

## 1. Save Flags & C++ Capture Hook

BDSP persists `FlagWork` flags up to `FLAG_END_SAVE_SIZE = 4000`. The highest Luminescent Platinum flag currently defined in `src/mod/externals/FlagWork_Enums.h` is `FLAG_CYRUS_SPEAR_PILLAR = 2770`. Reserve **`3500–3518`** as a contiguous, persistent block:

| Flag Range | Enum Names | Purpose |
| :--- | :--- | :--- |
| `3500–3505` | `FLAG_CAUGHT_ARTICUNO`, `FLAG_CAUGHT_ZAPDOS`, `FLAG_CAUGHT_MOLTRES`, `FLAG_CAUGHT_RAIKOU`, `FLAG_CAUGHT_ENTEI`, `FLAG_CAUGHT_SUICUNE` | Set permanently when the player catches the corresponding Legendary (`MonsNo`: `144, 145, 146, 243, 244, 245`). |
| `3506–3511` | `FLAG_BRIEFED_ARTICUNO` .. `FLAG_BRIEFED_SUICUNE` | Tracks which Legendaries Professor Rowan has already briefed the player on so newly caught Legendaries trigger only their new briefing lines. |
| `3512` | `FLAG_ROWAN_NEW_WORLD_CALLED` | Marks the Twinleaf doorstep summon as seen (also set if the player talks to Rowan directly in an already-cleared save). |
| `3513–3518` | `FLAG_LEARNED_TRAVEL_ARTICUNO` .. `FLAG_LEARNED_TRAVEL_SUICUNE` | Distinguishes first-time Guide NPC lesson from repeat quick-travel confirmation. |

### C++ Hook Design
- **Live Capture Hook (`src/mod/features/dex_form_flags.cpp`)**: `ZukanWork$$SetPoke` (`0x017dbce0`) is already hooked and receives `(monsno, get, sex, form, color)` on capture. When `get == DPData::GET_STATUS::GET` and `monsno` is in `{144, 145, 146, 243, 244, 245}`, set the corresponding `FLAG_CAUGHT_*` via `FlagWork::SetFlag(flag, true)`.
- **Retroactive Sync for Existing Saves**: Add a lightweight sync helper (invoked safely after save load / on entering `T02R0101`) that inspects `ZukanWork::IsGet` or the player's party/PC for those 6 species and backfills `3500–3505`.
- **Feature Registration**: Register any standalone helper in `CallFeatureHooks()` (`src/mod/features/main.cpp`) and `rom:/Data/ExtraData/Features/features.json` (or invoke directly from `dex_form_flags.cpp` to avoid a separate toggle).

---

## 2. Post-League Quest Trigger & Personalized Professor Rowan Briefing

Both fresh-clear and already-cleared saves route cleanly into Rowan's Lab (`PlaceData_T02R0101`):

1. **Fresh League Completion (Twinleaf Doorstep Trigger)**
   - Add a trigger box in Twinleaf's outdoor overworld block (`StopData_A*` outside the player's house `T01R0101`).
   - **Condition**: `_SYS_FLAG_GAME_CLEAR_GET` (`SYS_FLAG_GAME_CLEAR = 5`) is true, `FLAG_ROWAN_NEW_WORLD_CALLED (3512)` is false, and at least one of `3500–3505` is true.
   - **Behavior**: Rowan (or an Aide) intercepts the player outside their house, mentions energy resonating with their Legendary, asks them to meet in Sandgem Town Lab, and immediately sets `FLAG_ROWAN_NEW_WORLD_CALLED (3512)`.
2. **Already-Completed League Saves (Direct Lab Talk)**
   - Extend Professor Rowan's main talk script in `PlaceData_T02R0101` (`ev_script` for `t02r0101`).
   - **Condition**: `_SYS_FLAG_GAME_CLEAR_GET` is true and at least one `FLAG_CAUGHT_* (3500–3505)` is true while its paired `FLAG_BRIEFED_* (3506–3511)` is false.
   - Talking to Rowan also sets `FLAG_ROWAN_NEW_WORLD_CALLED (3512)` so the Twinleaf doorstep scene never replays later.
3. **Personalized Dialogue Branching (Never Generic)**
   - Rowan checks each of `3500–3505` individually in sequence.
   - Only for Legendaries whose catch flag is set does Rowan deliver that Legendary's New World intro, Sinnoh departure location, and Guide NPC name, then sets the corresponding `FLAG_BRIEFED_*` (`3506–3511`).
   - On repeat visits with no newly caught Legendaries, Rowan gives a short reminder listing **only** the departure spot(s) for the player's caught Legendary/Legendaries.

---

## 3. Six Sinnoh Departure Guides & 3-Beat Movement Animation

Outdoor Sinnoh NPCs live in the unified overworld area tables (`PlaceData_A*` in `masterdatas`), whereas interiors/dungeons use per-zone tables (`PlaceData_D24`, `PlaceData_R205AR0101`, etc.).

| Legendary (`MonsNo`) | Sinnoh Departure Spot | Guide NPC Theme | New World Starting Point | Movement Animation Feel |
| :--- | :--- | :--- | :--- | :--- |
| **Articuno (`144`)** | Lake Acuity (`L03`) | Frost Mountaineer | **Frostspire Ridge** (North-West) | Blizzard gust aura, upward ice-glide lift, frost landing |
| **Zapdos (`145`)** | Valley Windworks (`R205A` ext.) | Storm Engineer | **Voltcrest Plateau** (North-East) | Crackling lightning surge, high-speed arc dash, thunder touchdown |
| **Moltres (`146`)** | Stark Mountain (`R227` / `D24`) | Ash Tracker | **Emberpeak Crater** (East) | Rising heat-wave pillar, blazing ascent, ember descent |
| **Raikou (`243`)** | Sunyshore Cape (`C08` ext.) | Thunder Runner | **Tempest Savanna** (South-East) | Static shockwave burst, ground-sprint streak across horizon |
| **Entei (`244`)** | Fuego Ironworks (`R205A` ext.) | Forge Keeper | **Cinderforge Canyon** (South-West) | Magma tremor (`_CAMERA_SHAKE`), fiery leap forward |
| **Suicune (`245`)** | Lake Verity (`L01`) | Mist Watcher | **Mirage Lagoon** (West) | Rippling aurora mist, water-skimming glide over the lake |

### Guide NPC & 3-Beat Transition Flow (`ev_script`)
1. **Flag & Party Check**: Verify the matching `FLAG_CAUGHT_*` flag and scan party slots 0–5 via `_TEMOTI_MONSNO (543)` to confirm the required Legendary is in the party (and not an Egg). If stored in the PC, prompt the player to bring it.
2. **Lesson vs. Repeat Prompt**: Play the first-time teaching dialogue if `FLAG_LEARNED_TRAVEL_*` is false (then set it); otherwise show a short Yes/No departure prompt.
3. **3-Beat Animated Movement (No Instant Warp)**:
   - **Beat 1 — Departure (Sinnoh)**: Spawn the Legendary beside the player (`_OBJ_ADD`), play its cry + elemental VFX (`_CALL_EFFECT_OBJ = 1058`), pan/tilt camera (`_CAMERA_SET_COS_ANGLE = 875`, optional `_CAMERA_SHAKE = 972`), and move player + Legendary forward into a themed color fade.
   - **Beat 2 — Transit Cutscene**: Run a 2–3 second motion shot using BDSP's native transit pattern (`_CALL_SHIP_DEMO = 665` / camera track via `_LOAD_CAMERA_CONTROLLER = 1036` + `_CAMERA_CONTROLLER_PLAY = 1038`) — sky glide for Birds, horizon sprint/lake skim for Beasts — then execute `_MAP_CHANGE_NONE_FADE (286)` to the New World zone and that Legendary's `(X, Z)` landing coordinates.
   - **Beat 3 — Arrival (New World)**: Sweep camera onto the player (`_CAMERA_TARGET_DUMMY = 815` → `_CAMERA_TARGET_HERO = 814`), play landing VFX (`_CALL_EFFECT = 1052`), clean up effects (`_STOP_EFFECT`, `_RELEASE_EFFECT`), despawn temporary overworld Legendary, and restore player control.

---

## 4. New World Map MVP

Build the MVP as **one connected outdoor zone** (paired with `FLAG_ARRIVE_EXTRA_000 = 1000`) plus **one cloned interior Pokémon Center room**:

- **Spatial Layout**: 6 outer Legendary landing points (Frostspire Ridge, Voltcrest Plateau, Emberpeak Crater, Tempest Savanna, Cinderforge Canyon, Mirage Lagoon) connected by walkable grass-lined trails converging into a central **Haven Outpost** hub.
- **Working Pokémon Center**: Exterior hub building with bidirectional `MapWarp` into a dedicated cloned `PC0101` interior (Nurse Joy heal script + PC access) and a `ZenmetuZone` entry so blacking out respawns the player safely at the New World Pokémon Center.
- **NPCs (3–4 Total)**:
  1. **Nurse Joy** (inside Pokémon Center).
  2. **Return Guide NPC** (central hub — returns the player to Sinnoh with the short reverse animation).
  3. **2 Explorer / Researcher NPCs** (hub + trailhead — lore + hints pointing toward the other 5 Legendary arrival trails).
- **Terrain & Wild Encounters (Existing Pokémon Only)**:
  - Walkable terrain, collision bounds, and tall grass painted in `MapAttribute`.
  - Dedicated `FieldEncountTable` entry in `masterdatas` populated with Lv. 62–70 existing Sinnoh/National Dex Pokémon.
- **Unity & `Dpr.bin` Pipeline**: Export Switch AssetBundle from Unity using vanilla BDSP shaders/materials (following `scripts/unity/MegaCharizardAssetBundleSetup.cs`) and register in `romfs-delta/Data/StreamingAssets/AssetAssistant/Dpr.bin` via `scripts/patch_dpr_manifest.py`.

---

## 5. Phased Implementation Roadmap

| Phase | Scope | Primary Files / Tools | Exit Criteria |
| :--- | :--- | :--- | :--- |
| **Phase 1** | Flags `3500–3518`, `ZukanWork$$SetPoke` hook, retroactive sync | `src/mod/externals/FlagWork_Enums.h`, `src/mod/features/dex_form_flags.cpp`, `src/mod/features/main.cpp` | Catching each Legendary sets only its flag; existing saves with PC/party Legendaries auto-sync. |
| **Phase 2** | Twinleaf doorstep trigger, personalized Rowan Lab script, 6 Guide NPCs | `romfs-delta/.../masterdatas` (`PlaceData_*`, `StopData_*`), `romfs-delta/.../ev_script`, C# patcher | Fresh & already-cleared saves work; Rowan names only caught Legendaries; Guides enforce party check. |
| **Phase 3** | Reusable 3-beat departure/transit/arrival `ev_script` subroutine | `romfs-delta/.../ev_script`, camera/effect IDs | Smooth 3-beat animation for all 6 Legendaries with zero stuck cameras, leaked effects, or soft-locks. |
| **Phase 4** | New World outdoor zone, Poké Center interior, `MapWarp`, `ZenmetuZone`, `FieldEncountTable`, `Dpr.bin` | Unity bundle, `scripts/patch_dpr_manifest.py`, `masterdatas` | All 6 landing points work, wild grass battles trigger cleanly, Poké Center heals & handles blackout, Return Guide returns to Sinnoh. |

---

## 6. Engineering Premortem (By Phase)

Assume each phase failed in playtesting on Switch/Ryujinx. Below are the highest-probability failure modes, root causes, and preventive coding guardrails to enforce **before** runtime testing.

### Phase 1 Premortem — Save Flags & C++ Capture Hook

| Likely Failure Mode | Root Cause | Preventive Coding Guardrail | Pre-Flight Verification |
| :--- | :--- | :--- | :--- |
| **Flag fires on "Seen" instead of "Caught" (or never fires on catch)** | `ZukanWork$$SetPoke` is called for both `SEEN` and `GET`; wrong `DPData::GET_STATUS` enum comparison. | Verify exact `DPData::GET_STATUS` enum definition in `src/mod/externals/` before writing the condition; strictly check `get == DPData::GET_STATUS::GET`. | Unit-check enum integer values in headers; test both encountering-and-fleeing (flag stays `false`) and catching (flag turns `true`). |
| **Co-op / gifted / raid catch bypasses `SetPoke`** | Some custom reward paths write directly to Party/Box without invoking `ZukanWork$$SetPoke`. | Pair the `SetPoke` hook with the retroactive Party/PC/Pokédex sync helper triggered when entering `T02R0101` or talking to Rowan, so any owned Legendary guarantees its flag is set. | Test both a normal wild/static catch and a PKLumiHex-injected Legendary in Party/PC. |
| **Silent Flag ID collision with Luminescent Platinum scripts** | LP `ev_script` files sometimes use raw numeric flag IDs not declared in `FlagWork_Enums.h`. | Never assume an unlisted ID is free; scan all `ev_script` assets in `romfs-delta` and `romfs` for references to `2800–2819` before locking the block. | Automated C# scan script over `ev_script` confirming `0` existing references to `2800–2819`. |
| **Null-pointer crash on boot or title screen** | Calling `FlagWork::SetFlag` or `PlayerWork::get_zukan()` before IL2CPP classes/save data are initialized. | Guard every hook path with `PlayerWork::getClass()->initIfNeeded()` and `FlagWork::getClass()->initIfNeeded()`, and never run retroactive sync in static/boot init. | Boot from cold launch through title screen → Continue → New Game without crashes. |
| **Hook silently disabled in release build** | Adding a new `features.json` entry with a mismatched key name or forgetting to update `romfs` copy. | Fold the 6-species check directly inside the already-active `ZukanWork$$SetPoke` hook in `dex_form_flags.cpp` (no fragile extra toggle needed). | Confirm `exl_dex_form_flags_main()` is unconditionally active in `main.cpp`. |

### Phase 2 Premortem — Post-League Trigger, Rowan Briefing & 6 Guide NPCs

| Likely Failure Mode | Root Cause | Preventive Coding Guardrail | Pre-Flight Verification |
| :--- | :--- | :--- | :--- |
| **Twinleaf doorstep infinite loop / soft-lock** | `StopData_A*` trigger re-fires every frame or every time the player exits `T01R0101`, or collides with vanilla post-game Mom/Rival triggers. | Set `FLAG_ROWAN_NEW_WORLD_CALLED (3512) = true` **before** ending the script (and on any early exit), and gate on `SYS_FLAG_GAME_CLEAR && !3512 && any(2800..2805)`. | Step in and out of `T01R0101` twice after trigger; verify it fires exactly once and never blocks vanilla National Dex scenes. |
| **Already-cleared save misses Rowan or replays Twinleaf** | Talking to Rowan doesn't set `3512`, or Rowan's script checks `3512` as a prerequisite instead of `SYS_FLAG_GAME_CLEAR`. | Make Rowan's Lab script depend **only** on `SYS_FLAG_GAME_CLEAR` + `FLAG_CAUGHT_*`, and have Rowan's script set `3512 = true` as a side effect. | Load an already-cleared save directly in Sandgem Lab → verify briefing triggers → fly to Twinleaf and step outside house → verify no duplicate summon. |
| **Blank dialogue boxes or Switch crash on custom text** | Missing/misspelled MSBT message label or mismatched label index between `ev_script` and message bundle. | Keep all new New World strings in one dedicated message table/prefix (`nw_rowan_*`, `nw_guide_*`) and validate every `_TALKMSG` / `_TALK_KEYWAIT` label against the compiled message bundle. | Automated script cross-checking 100% of referenced `ev_script` message labels against the patched message asset. |
| **Party check off-by-one or accepts Eggs** | Loop checks `1..6` instead of `0..5` (missing lead slot or reading OOB), or doesn't skip Eggs. | Write one shared `ev_script` subroutine `sub_check_party_species(target_monsno)` looping `0..5` with `_TEMOTI_MONSNO` and skipping Egg slots; call it from all 6 Guides. | Test with the Legendary in slot 0, slot 5, in PC only, and alongside a second Legendary. |
| **Guide NPC spawns inside water/trees or wrong overworld chunk** | Outdoor Sinnoh uses `PlaceData_A*` area blocks rather than per-route tables; guessing `(X, Z)` places NPCs on blocked tiles. | Inspect exact `PlaceData_A*` block ownership and `MapAttribute` walkability for all 6 coordinates via C# script before patching; sync `romfs-delta` → `romfs` atomically. | Automated coordinate dump verifying each Guide's tile and adjacent player interaction tile are walkable and unoccupied. |

### Phase 3 Premortem — 3-Beat Animated Movement Transition

| Likely Failure Mode | Root Cause | Preventive Coding Guardrail | Pre-Flight Verification |
| :--- | :--- | :--- | :--- |
| **Frozen camera or stuck player input after arrival** | `_CAMERA_TARGET_DUMMY` / `_LOAD_CAMERA_CONTROLLER` not restored to `_CAMERA_TARGET_HERO`, or script exits without unlocking movement. | Implement **one** shared transition subroutine parameterized by `(species_id, effect_id, dest_zone, dest_x, dest_z)` with a mandatory cleanup footer (`_STOP_EFFECT`, `_RELEASE_EFFECT`, `_CAMERA_TARGET_HERO`, input unlock). | Test all 6 departures and immediately walk, open X-menu, and enter a wild battle upon landing. |
| **Permanent black/white screen after warp** | `_MAP_CHANGE_NONE_FADE (286)` used without a guaranteed matching fade-in on the destination arrival script. | Always pair `_FADE_OUT` with an explicit `_FADE_IN` + wait on the destination map's arrival routine; never rely on implicit engine fade recovery. | Verify screen brightness and UI visibility after every single transition (including repeat fast-travel and Return Guide). |
| **Overworld Legendary spawn crash / invisible model** | Invalid `ObjectID` / `AssetID` passed to `_OBJ_ADD` or uncached Pokémon model on Switch. | Pull the exact verified `AssetID` / `CharacterGraphics` IDs for `144, 145, 146, 243, 244, 245` directly from BDSP's existing Ramanas Park / follow-mon tables rather than guessing. | Automated lookup confirming all 6 overworld `AssetID`s resolve to existing bundles in `Dpr.bin`. |
| **Effect / audio leak across map change** | Looping particle effect or BGM/SE started in Beat 1 isn't stopped before `_MAP_CHANGE`. | Explicitly call `_STOP_EFFECT` and `_RELEASE_EFFECT` on Beat 1's handle prior to `_MAP_CHANGE`, and spawn Beat 3's landing VFX on a fresh handle. | Depart twice in a row (Sinnoh → New World → Sinnoh → New World) and verify zero lingering VFX or doubled audio. |

### Phase 4 Premortem — New World Map MVP & Asset Pipeline

| Likely Failure Mode | Root Cause | Preventive Coding Guardrail | Pre-Flight Verification |
| :--- | :--- | :--- | :--- |
| **Blackout / Fly / Teleport soft-lock** | Missing `ZenmetuZone` entry for the New World ZoneID, or Fly/Escape Rope leaves the player in an invalid zone state. | Register a `ZenmetuZone` entry pointing to the New World Pokémon Center Nurse Joy tile; explicitly configure `MapInfo` (`IsFly`, `IsEscape`, `IsBicycle`) to match MVP behavior. | Intentionally wipe out in tall grass and confirm clean respawn at the New World Pokémon Center. |
| **One-way Pokémon Center door trap** | Cloned `PC0101` interior exit `MapWarp` still points to its original Sinnoh town instead of the New World hub. | Assign the New World Pokémon Center its own ZoneID and patch **both** exterior→interior and interior→exterior `MapWarp` entries in the same script. | Enter and exit the Pokémon Center 3 times; verify exit coordinates land cleanly on the hub doormat facing south. |
| **Pink shaders, invisible terrain, or crash on Switch** | Unity AssetBundle exported with wrong compression/CRC, non-vanilla shaders, or stale `Dpr.bin` hash/dependencies. | Use only vanilla BDSP materials/shaders, export with the proven Switch bundle pipeline (`MegaCharizardAssetBundleSetup.cs`), and update `Dpr.bin` exclusively via `scripts/patch_dpr_manifest.py`. | Run a manifest integrity check verifying bundle path, CRC, and dependencies exist in both `romfs-delta` and `romfs`. |
| **Tall grass never triggers battles (or crashes on encounter)** | `MapAttribute` grass tile ID doesn't match grass encounter code, `FieldEncountTable` lacks the ZoneID, or slot probabilities don't sum to 100%. | Validate `FieldEncountTable` via C# round-trip test (exact slot count, weights sum to 100%, valid existing `MonsNo`, Lv. 62–70) and verify `MapAttribute` grass flags. | Walk in each of the 6 perimeter grass patches and trigger at least one wild battle per patch. |
| **Landing point stuck in wall / cliff / water** | Coordinates `(X, Z)` for one of the 6 arrival points fall on a non-walkable `MapAttribute` tile or outside collision bounds. | Run an automated C# grid check verifying all 6 arrival `(X, Z)` coordinates and their 8 surrounding tiles are walkable ground before exporting `ev_script`. | Arrive via all 6 Legendaries and walk from each starting point all the way to the Central Hub Pokémon Center. |
| **`romfs-delta` vs. `romfs` drift causing phantom bugs** | Patching `romfs-delta` without mirroring modified bundles into `romfs` (or editing manually). | Make every patcher idempotent and have it write to `romfs-delta` and mirror to `romfs` in one step, followed by a read-back verification pass. | `cmp` / checksum comparison confirming patched `masterdatas`, `ev_script`, and `Dpr.bin` match between `romfs-delta` and `romfs`. |
