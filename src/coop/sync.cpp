// Live 2v2: both games play the same battle, each player choosing for their
// own Pokémon.
//
// In a duo tag battle each game has the same four battle clients:
//   0 = you (your controller), 1 and 3 = the opponent's two sides, 2 = your partner.
// Normally the game's AI chooses for clients 1, 2 and 3. Here:
//   - Both games seed the battle with the server's seed (BATTLE_START).
//   - Every turn, when the battle collects everyone's choices
//     (Section_StoreActions.createPokeAction_FromClientInstruction, hooked
//     by the Mega module, which calls SyncActions), your game sends what
//     you chose. The host also sends the opponent's choices. Then it waits
//     for the server's BATTLE_TURN with your partner's choices.
//   - Your partner's choices replace the AI's for client 2. On the joining
//     game, the host's opponent choices replace the AI's for clients 1 and 3.
//     So the opponent does the same thing in both games.
//   - Each player also sends a fingerprint of every Pokémon's HP at the start
//     of the turn. If the two games ever differ, chat says so and both keep
//     playing their own battle from there.
//
// Partner choices are copied as-is (the game's raw action words). In each
// game your partner stands in the other slot, so if a move that targets "my
// ally" lands on the wrong Pokémon, we need to translate its target. The
// [sync] log lines record every raw action so we can work out the layout.
//
// Runs on the battle (game) thread. Waiting for your partner pauses your game
// until their choice arrives (at most ~95 s, then the AI takes over).

#include <cstdio>
#include <cstring>

#include "nn/result.h"
#include "exlaunch.hpp"
#include "nn/os.h"
#include "externals/Dpr/Battle/Logic/BATTLE_SETUP_PARAM.h"
#include "externals/Dpr/Battle/Logic/BTL_PARTY.h"
#include "externals/Dpr/Battle/Logic/BTL_POKEPARAM.h"
#include "externals/Dpr/Battle/Logic/SVCL_ACTION.h"
#include "externals/Dpr/Battle/Logic/Section.h"

#include "coop.hpp"

namespace coop {

namespace {
using namespace Dpr::Battle::Logic;

constexpr uint8_t kFormat = 1;
constexpr int kMaxActs = 3;
constexpr uint64_t kWaitMs = 95000;

struct Acts {
    uint8_t n = 0;
    uint64_t raw[kMaxActs] = {};
};

struct Sync {
    bool active = false;
    bool amHost = false;
    bool desynced = false;
    uint16_t lobby = 0;
    uint16_t turn = 1;
    uint8_t seenMask = 0;
    bool haveTurn = false;
    Acts partner;          // partner's own choices -> client 2
    Acts enemy[2];         // host's opponent choices -> clients 1 and 3 (joiner only)
    bool haveEnemy = false;
    BATTLE_SETUP_PARAM::Object* param = nullptr;
};
Sync gSync;

Acts readActs(SVCL_ACTION::Object* ins, uint8_t client) {
    Acts a;
    uint8_t n = SVCL_ACTION::GetNumAction(ins, client);
    for (uint8_t i = 0; i < n && a.n < kMaxActs; i++) {
        auto* p = SVCL_ACTION::Get(ins, client, i);
        if (p != nullptr) a.raw[a.n++] = static_cast<uint64_t>(p->fields.raw);
    }
    return a;
}

void writeActs(SVCL_ACTION::Object* ins, uint8_t client, const Acts& a) {
    uint8_t n = SVCL_ACTION::GetNumAction(ins, client);
    for (uint8_t i = 0; i < n && i < a.n; i++) {
        auto* p = SVCL_ACTION::Get(ins, client, i);
        if (p != nullptr) p->fields.raw = static_cast<long>(a.raw[i]);
    }
}

// Fingerprint of every Pokémon's HP, in the host's client order (host, foe 1,
// joiner, foe 2), so both games compute the same number for the same state.
uint32_t hpHash(Section::Object* sec) {
    uint32_t h = 2166136261u;
    for (int k = 0; k < 4; k++) {
        uint8_t client = static_cast<uint8_t>(k);
        if (!gSync.amHost && (k == 0 || k == 2)) client = static_cast<uint8_t>(2 - k);  // joiner: swap you/partner
        auto* party = sec->GetPokeParty(client);
        if (party == nullptr || party->fields.m_pMember == nullptr) continue;
        uint8_t count = party->fields.m_memberCount;
        for (uint8_t i = 0; i < count && i < party->fields.m_pMember->max_length; i++) {
            auto* bpp = party->fields.m_pMember->m_Items[i];
            uint32_t hp = bpp ? static_cast<uint32_t>(bpp->GetValue(BTL_POKEPARAM::ValueID::BPP_HP)) : 0xFFFF;
            h = (h ^ hp) * 16777619u;
        }
        h = (h ^ 0xAB) * 16777619u;
    }
    return h;
}

size_t putActs(uint8_t* b, size_t off, uint8_t role, const Acts& a) {
    b[off++] = role;
    b[off++] = a.n;
    for (uint8_t i = 0; i < a.n; i++) {
        memcpy(b + off, &a.raw[i], 8);
        off += 8;
    }
    return off;
}

// One turn's exchange: send ours, wait for the server's combined turn.
void exchange(Section::Object* sec, SVCL_ACTION::Object* ins) {
    uint8_t out[128];
    uint32_t hash = hpHash(sec);
    size_t n = 0;
    out[n++] = kFormat;
    memcpy(out + n, &hash, 4);
    n += 4;
    Acts mine = readActs(ins, 0);
    out[n++] = gSync.amHost ? 3 : 1;  // number of entries
    n = putActs(out, n, 0, mine);
    if (gSync.amHost) {
        n = putActs(out, n, 1, readActs(ins, 1));
        n = putActs(out, n, 3, readActs(ins, 3));
    }
    SendBattleAction(gSync.lobby, gSync.turn, out, n);
    Log("[sync] turn %d: sent %d action(s), first raw %016llx, hp %08x", gSync.turn, mine.n,
        static_cast<unsigned long long>(mine.n ? mine.raw[0] : 0), hash);

    static uint8_t buf[1024];
    size_t len = 0;
    uint64_t start = NowMs();
    while ((len = GetBattleTurn(gSync.turn, buf, sizeof(buf))) == 0) {
        if (!IsConnected() || GetLobby().id != gSync.lobby || NowMs() - start > kWaitMs) {
            Log("[sync] turn %d: no answer from your partner, the game's AI takes over", gSync.turn);
            ChatPush("", "Lost sync with your partner: the game's AI plays their side from here.");
            gSync.active = false;
            return;
        }
        svcSleepThread(5 * 1000000);  // 5 ms
    }

    // BATTLE_TURN: lobby u16, turn u16, count u8, count x (player u16, len u16, data)
    gSync.haveTurn = false;
    gSync.haveEnemy = false;
    size_t off = 4;
    uint8_t count = buf[off++];
    for (uint8_t i = 0; i < count && off + 4 <= len; i++) {
        uint16_t pid, dl;
        memcpy(&pid, buf + off, 2);
        memcpy(&dl, buf + off + 2, 2);
        off += 4;
        const uint8_t* d = buf + off;
        off += dl;
        if (off > len || pid == MyPlayerId() || dl < 6 || d[0] != kFormat) continue;
        uint32_t theirHash;
        memcpy(&theirHash, d + 1, 4);
        if (theirHash != hash && !gSync.desynced) {
            gSync.desynced = true;
            Log("[sync] turn %d: the two battles differ (hp %08x here, %08x there)", gSync.turn, hash, theirHash);
            ChatPush("", "Heads up: your battle and your partner's have drifted apart (sync check failed).");
        }
        size_t q = 6;
        uint8_t entries = d[5];
        for (uint8_t e = 0; e < entries && q + 2 <= dl; e++) {
            uint8_t role = d[q], an = d[q + 1];
            q += 2;
            Acts a;
            for (uint8_t k = 0; k < an && q + 8 <= dl; k++, q += 8) {
                if (a.n < kMaxActs) memcpy(&a.raw[a.n++], d + q, 8);
            }
            if (role == 0) {
                gSync.partner = a;
                gSync.haveTurn = true;
            } else if (!gSync.amHost && (role == 1 || role == 3)) {
                gSync.enemy[role == 1 ? 0 : 1] = a;
                gSync.haveEnemy = true;
            }
        }
    }
    if (!gSync.haveTurn) Log("[sync] turn %d: partner sent nothing (timed out?), AI chooses for them", gSync.turn);
    else
        Log("[sync] turn %d: partner chose %d action(s), first raw %016llx", gSync.turn, gSync.partner.n,
            static_cast<unsigned long long>(gSync.partner.n ? gSync.partner.raw[0] : 0));
    gSync.turn++;
}
}  // namespace

void SyncBegin(void* setupParam, bool amHost) {
    LobbyView l = GetLobby();
    gSync = Sync{};
    if (l.id == 0 || l.state != 1 || setupParam == nullptr) return;
    gSync.active = true;
    gSync.amHost = amHost;
    gSync.lobby = l.id;
    gSync.param = static_cast<BATTLE_SETUP_PARAM::Object*>(setupParam);
    uint64_t seed = BattleSeed();
    if (seed != 0) gSync.param->fields.recRandSeed = seed;
    Log("[sync] live duo battle: lobby %d, %s, seed %016llx", l.id, amHost ? "host" : "joiner",
        static_cast<unsigned long long>(seed));
}

void SyncEnd() {
    if (gSync.active) Log("[sync] battle over after %d turns%s", gSync.turn - 1, gSync.desynced ? " (drifted apart)" : "");
    gSync = Sync{};
}

void SyncActions(void* section, void* instructions, uint8_t clientID) {
    if (!gSync.active || section == nullptr || instructions == nullptr || clientID > 3) return;
    auto* sec = static_cast<Section::Object*>(section);
    auto* ins = static_cast<SVCL_ACTION::Object*>(instructions);

    // The battle asks for each client once per turn; seeing one again means a new turn.
    uint8_t bit = static_cast<uint8_t>(1u << clientID);
    if (gSync.seenMask & bit) gSync.seenMask = 0;
    if (gSync.seenMask == 0) {
        if (gSync.turn == 1)
            Log("[sync] seed the game is using: %016llx", static_cast<unsigned long long>(gSync.param->fields.recRandSeed));
        exchange(sec, ins);
        if (!gSync.active) return;
    }
    gSync.seenMask |= bit;

    if (clientID == 2 && gSync.haveTurn) writeActs(ins, 2, gSync.partner);
    if (!gSync.amHost && gSync.haveEnemy && (clientID == 1 || clientID == 3))
        writeActs(ins, clientID, gSync.enemy[clientID == 1 ? 0 : 1]);
}

}  // namespace coop
