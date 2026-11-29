# In-game team battles: integration plan

Status: **server and app are done; the in-game part is planned here but not built yet.**

| Piece | Status |
|---|---|
| Server lobbies, invites, ready, shared seed, turn relay, timeouts, results, team badges, helpers | ✅ done, tested (`server/internal/coop`) |
| Gyms and Elite Four solo/duo only, Champion up to 4 | ✅ enforced by the server |
| App: open lobby, invite, join, ready, start, report result | ✅ done, tested (`server/internal/launcher`) |
| Game: see others on your map (markers) | ✅ written (`src/coop/ghosts.cpp`), untested in game |
| Game: report caught legendaries to the room | ✅ written (`src/coop/legend.cpp`), untested in game |
| Game: legendary someone else owns → battle without Poké Balls; unclaimed ones released after a failed catch | ✅ written (`src/coop/bridge.cpp` + Mega's `SetupBattleWild`), untested in game |
| Game: **team challenges**: each teammate fights the leader in their own game; the game reports the result automatically; the team wins if everyone wins | ✅ written (`src/coop/battle.cpp` + Mega's `SetupBattleTrainer`), untested in game |
| Game: `[probe]` log line for every trainer battle (rule, trainer IDs, partner ID) | ✅ written; collects the data step 1 needs |
| Game: **tag battles (stage 1)**: your teammate's real team fights beside you in a 2-vs-2 multi battle, with the game's AI picking their moves | ✅ written (`src/coop/team.cpp`), untested in game |
| Game: fully live 2-vs-2 (each player picks their own moves, synced every turn) | ⏳ stage 2, after stage 1 works in game |

How a team challenge works today:
1. The team opens a lobby in the app and the host presses Start.
2. Each player's **next trainer battle** in their own game counts for the team.
3. When they're back in the overworld, `battle.cpp` reads the result from `BATTLE_SETUP_PARAM.result`, which it sets to a marker at setup so "unchanged" means "not finished", and sends `BATTLE_REPORT`.
4. When everyone has reported, the server ends the lobby. The team wins only if everyone won, and on a win the badge is recorded for the whole team.
5. Players without the co-op module can still have the host report the result by hand.

A player's **app and game are linked** by identity (same name and trainer ID in the same room). The lobby is made in the app, and the game hears `BATTLE_LOBBY` / `BATTLE_START` and reports for it.

**Unknowns the first test settles:** `BtlResult` is assumed to be 1 for a win. Every report logs the raw code as `[probe] battle result code N`, so check that it says 1 after a win.

## Why this lives in subsdk2, not subsdk3

The functions a battle sync must hook are **already hooked by the Mega module (subsdk2)**:

| Function | Offset | Used for |
|---|---|---|
| `SetupBattleTrainer` | `0x02c3b800` | Turn a gym or Elite Four fight into a 2-vs-2 multi battle, inject the partner's party, set the shared seed |
| `SetupBattleWild` | `0x02c3abc0` | Ask the server before a legendary encounter; cancel it if someone else owns that species |
| `createPokeAction_FromClientInstruction` | `0x021cdad0` | Capture the local player's chosen move each turn and send it as `BATTLE_ACTION` |
| `setupPokeAction_FromClientInstruction` | `0x021cdbf0` | Feed the partner's move (from `BATTLE_TURN`) into the partner slot instead of the AI |

Two exlaunch trampolines on the same address collide, as `src/mega/main.cpp` notes. So the battle code has to go **inside the existing subsdk2 callbacks**. subsdk3 can expose its network connection to subsdk2 through a small exported C function table, so subsdk2 doesn't need its own socket.

## Steps

1. **Start a team battle**
   - When you talk to a gym leader, an Elite Four member or Cynthia while in a lobby the server has started, read the lobby (kind, target, members, seed) from subsdk3.
   - In `SetupBattleTrainer`, switch the rule to a multi battle, put the partner's team (sent once at `BATTLE_START`, serialised `PokemonParam`s) in the ally slot, and seed the battle RNG with the lobby seed.
   - With every game using the same seed and the same inputs, every game computes the same battle. That's "lockstep".
2. **Exchange moves every turn**
   - `createPokeAction_FromClientInstruction`: when the local player confirms a move, send `BATTLE_ACTION {turn, data}`, where data is the serialised action (move slot / target / switch / item).
   - Wait until `BATTLE_TURN` arrives with everyone's actions, then let the turn run.
   - `setupPokeAction_FromClientInstruction`: for the partner's slot, use their action from `BATTLE_TURN` instead of the AI's choice.
   - An empty action means the partner timed out or disconnected: fall back to the AI for that slot, which the server already allows.
   - At the end, the host sends `BATTLE_RESULT`, and the server records badges for the team.
3. **Legendary guard (done)**
   - Mega's `SetupBattleWild` calls `coop_legend_check` (exported by subsdk3). For a tracked legendary, the co-op client sends `LEGEND_RESERVE` and waits up to 0.8 s. Ordinary Pokémon never wait.
   - If someone else owns it or is battling it, the battle runs with `isCantUseBall = true`: you can fight, but you can't catch it.
   - If it was reserved for you and isn't in your party ~10 s after you're back in the field, it's released (`LEGEND_RESULT escaped`). If it is in your party, the party scan confirms the catch.
   - If subsdk3 isn't installed, the lookup fails once and the Mega module behaves exactly as before.

## How to test (once there's a test loop)

1. Use one real game plus a bot from `coop-sim` that answers lobby messages, to check that the game sends `BATTLE_ACTION` every turn. Watch it with `coop-server -v`.
2. Two real games against the same gym leader: compare HP after every turn. Any difference means the games are out of sync.
3. Unplug one player mid-battle: the other should carry on with the AI controlling the partner.

## Tag battles (stage 1)

1. When your team challenge starts, your game sends your party to the server (`PARTY_SHARE`, 0x3E). The data is the game's own Pokémon bytes, copied as-is. The server passes it to your teammates' games (`PARTY_DATA`, 0x3F), including games that connect later.
2. When a teammate's team has arrived and you start a trainer battle, the Mega module's `SetupBattleTrainer` hook asks the co-op client first (`coop_tag_battle_override`):
   - The rule becomes Double.
   - A trainer who was alone is doubled, so it's 2 vs 2.
   - A partner is added: by default it uses the opponent's trainer data, so it looks like that trainer. Set `partner_trainer = N` in `pokemon-coop.ini` to use another trainer's look.
3. Right after setup, `team.cpp` replaces the partner's party (battle client 2) with your teammate's Pokémon. The Mega module skips handing Mega Stones to that client.
4. Story tag battles (which already have a partner) are left alone. Set `tag_battles = off` to turn this off.
5. With 3–4 players, the first teammate's team is used, since a multi battle has room for one partner.

**What the first test checks**, in `pokemon-coop-log.txt`:
- `Shared your team (N Pokémon …)` on both games.
- `Got player #X's team`.
- `Tag battle: you + teammate vs …`.
- `Tag battle: N of player #X's Pokémon are fighting beside you`.
- If it says "unexpected size" or "didn't make a partner slot", send the log.

## Everything in the game: chat and Solo / Duo

The co-op module draws its own overlay on top of the game (`src/coop/overlay.cpp`). It uses the same Dear ImGui + NVN renderer as Luminescent's debug menu (`src/common/imgui_backend`).

**Chat (in the game):**
- Press **T** or **Enter** to type, **Enter** to send, **Esc** to close.
- New messages show at the bottom left for 12 seconds.
- Typing needs Ryujinx's keyboard passthrough: *Options → Settings → Input → Enable direct keyboard access (HID) support*.
- While you type, the game doesn't see your controller, so keys mapped to buttons don't move you.

**Solo / Duo (in the game):** when a trainer battle is about to start and someone else is in your room, the battle script pauses and a box appears. This is the script engine's `RunEvCmd` hook on `_TRAINER_BTL_SET`, in `src/coop/duo.cpp`.
- **Solo**: the battle runs normally.
- **Duo**:
  - Opens a 2-player duo on the server for that trainer.
  - Posts `[DUO] … come talk to the same trainer to join me` in everyone's in-game chat.
  - Waits. **B** battles solo instead.
- A player who walks up to **the same trainer** while a duo is open gets **Join <name>** / **Solo**.
- Once both have joined and both teams have arrived, both games start the battle as a 2v2 tag battle with the other player's real team beside you (stage 1: the game's AI picks your partner's moves).
- Settings in `pokemon-coop.ini`:
  - `duo_ask = all` (default) asks before every trainer battle while someone else is in the room.
  - `duo_ask = off` never asks.
  - `duo_ask = 246,247,…` asks only for those trainer IDs. Every battle logs its trainer ID as `[probe] trainer battle: … enemies N`.

**Limits:**
- A trainer you've already beaten won't battle again, so you can only join a duo against a trainer you haven't beaten.
- Controller-only players can see chat and answer Solo / Duo, but need a keyboard to type.

## Live 2v2 (stage 2): both games play the same battle

In a duo, each of you picks moves for your own Pokémon, and those choices play out in both games (`src/coop/sync.cpp`).
- Both games seed the battle with the server's seed from `BATTLE_START`. The seed is written into `BATTLE_SETUP_PARAM.recRandSeed`.
- Every turn, the Mega module's `createPokeAction_FromClientInstruction` hook first calls `coop_sync_actions`:
  - Your game sends your choices for the turn as the battle's raw action words.
  - The host also sends the opponent's choices.
  - Each game also sends a fingerprint of every Pokémon's HP at the start of the turn.
- The server answers with `BATTLE_TURN` once both have sent.
  - Your partner's choices replace the AI's for battle client 2.
  - On the joining game, the host's opponent choices replace the AI's for clients 1 and 3.
- While your partner is choosing, your game waits. After ~90 s with no answer, the AI takes over their side.
- If the HP fingerprints ever differ, chat says the battles drifted apart. Both games then finish on their own.

**What the first test settles** (all in `pokemon-coop-log.txt`, `[sync]` lines):
1. Does the game use our seed? Look for `seed the game is using:` on turn 1. It should match `seed` from `live duo battle:` and be the same on both PCs. If not, the game picks its own seed and we need to hook its random number setup.
2. Do the moves match? Use a move on the opponent, then check both screens show the same thing.
3. Ally targeting. Your partner stands in the other slot in each game. If a move aimed at "my ally" hits the wrong Pokémon, the target needs translating. The raw action words in the log show where the target is stored.
4. Fainted Pokémon. Replacements after a faint are chosen in a different step that isn't synced yet, so the AI picks your partner's next Pokémon. That's the next piece to add.
5. Moves that hit both sides (Earthquake, Surf) may roll damage in a different order, because your positions are swapped between the two games. The HP fingerprint will catch it if that happens.
