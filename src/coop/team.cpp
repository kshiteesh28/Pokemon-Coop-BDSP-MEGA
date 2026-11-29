// Tag battles with your teammate's real team.
//
// When your team challenge starts, your game shares your party through the
// server. When a teammate's party has arrived and you start a trainer battle,
// the battle becomes a 2-vs-2 multi battle:
//   - your Pokémon on the left, controlled by you,
//   - your teammate's actual Pokémon on the right, controlled by the game's AI,
//   - against the trainer (doubled, if they were alone, so it's 2 vs 2).
// Your teammate's game does the same from their side, so both of you fight
// the leader together with both teams, and both results are reported.
//
// A party is shared as the game's own Pokémon data, copied byte for byte:
//   u8 count, then per Pokémon:
//   u16 coreLen, u16 calcLen, u8 isEncoded, u8 isFastMode, core bytes, calc bytes
//
// Main thread only. Called from battle.cpp (field tick, battle setup) and
// from the Mega module's SetupBattleTrainer hook through bridge.cpp.

#include "nn/result.h"
#include "exlaunch.hpp"
#include "externals/Dpr/Battle/Logic/BATTLE_SETUP_PARAM.h"
#include "externals/Dpr/Battle/Logic/BtlRule.h"
#include "externals/PlayerWork.h"
#include "externals/Pml/PokeParty.h"
#include "externals/Pml/PokePara/PokemonParam.h"

#include "coop.hpp"
#include "protocol.hpp"

namespace coop {

namespace {
using Pml::PokePara::PokemonParam;

constexpr size_t kMaxTeamBytes = 3072;
constexpr int kPartnerClient = 2;  // battle clients: 0 you, 1 enemy, 2 partner, 3 second enemy

uint16_t gSharedForLobby = 0;  // lobby we've already sent our party to
bool gTagPending = false;      // set by TagBattleOverride, used right after setup

System::Byte_array* coreBytes(PokemonParam::Object* pp) {
    auto* acc = pp->fields.m_accessor;
    return acc ? acc->fields.m_pCoreData : nullptr;
}
System::Byte_array* calcBytes(PokemonParam::Object* pp) {
    auto* acc = pp->fields.m_accessor;
    return acc ? acc->fields.m_pCalcData : nullptr;
}

size_t serializeParty(Pml::PokeParty::Object* party, uint8_t* out, size_t cap) {
    if (party == nullptr || cap < 1) return 0;
    uint32_t count = party->fields.m_memberCount;
    if (count > 6) count = 6;
    size_t n = 1;
    uint8_t written = 0;
    for (uint32_t i = 0; i < count; i++) {
        auto* pp = party->GetMemberPointer(i);
        if (pp == nullptr) continue;
        auto* core = coreBytes(pp);
        auto* calc = calcBytes(pp);
        if (core == nullptr || core->max_length == 0) continue;
        uint16_t coreLen = static_cast<uint16_t>(core->max_length);
        uint16_t calcLen = calc ? static_cast<uint16_t>(calc->max_length) : 0;
        if (n + 6 + coreLen + calcLen > cap) break;
        memcpy(out + n, &coreLen, 2);
        memcpy(out + n + 2, &calcLen, 2);
        out[n + 4] = pp->fields.m_accessor->fields.m_accessState.isEncoded;
        out[n + 5] = pp->fields.m_accessor->fields.m_accessState.isFastMode;
        n += 6;
        memcpy(out + n, core->m_Items, coreLen);
        n += coreLen;
        if (calcLen) memcpy(out + n, calc->m_Items, calcLen);
        n += calcLen;
        written++;
    }
    out[0] = written;
    return written ? n : 0;
}

// Copies one shared Pokémon's bytes into a freshly made PokemonParam.
PokemonParam::Object* makePokemon(const uint8_t* p, uint16_t coreLen, uint16_t calcLen, bool encoded, bool fast) {
    auto* pp = PokemonParam::newInstance(static_cast<int32_t>(1), static_cast<uint16_t>(5), static_cast<uint64_t>(0));
    if (pp == nullptr) return nullptr;
    auto* core = coreBytes(pp);
    auto* calc = calcBytes(pp);
    if (core == nullptr || core->max_length != coreLen || (calcLen && (calc == nullptr || calc->max_length != calcLen))) {
        Log("Teammate's Pokémon data has an unexpected size (%d/%d), skipped", coreLen, calcLen);
        return nullptr;
    }
    memcpy(core->m_Items, p, coreLen);
    if (calcLen) memcpy(calc->m_Items, p + coreLen, calcLen);
    // CoreParam keeps its own pointers to the same buffers; if they're separate copies, fill them too.
    auto* ownCore = static_cast<System::Byte_array*>(pp->fields.m_coreData);
    auto* ownCalc = static_cast<System::Byte_array*>(pp->fields.m_calcData);
    if (ownCore && ownCore != core && ownCore->max_length == coreLen) memcpy(ownCore->m_Items, p, coreLen);
    if (calcLen && ownCalc && ownCalc != calc && ownCalc->max_length == calcLen)
        memcpy(ownCalc->m_Items, p + coreLen, calcLen);
    pp->fields.m_accessor->fields.m_accessState.isEncoded = encoded;
    pp->fields.m_accessor->fields.m_accessState.isFastMode = fast;
    return pp;
}

// Puts the teammate's Pokémon into the partner's party. Returns how many.
int fillPartnerParty(Pml::PokeParty::Object* target, const uint8_t* data, size_t len) {
    if (target == nullptr || len < 1) return 0;
    uint8_t count = data[0];
    size_t off = 1;
    int placed = 0;
    for (uint8_t i = 0; i < count && placed < 6; i++) {
        if (off + 6 > len) break;
        uint16_t coreLen, calcLen;
        memcpy(&coreLen, data + off, 2);
        memcpy(&calcLen, data + off + 2, 2);
        bool encoded = data[off + 4] != 0, fast = data[off + 5] != 0;
        off += 6;
        if (off + coreLen + calcLen > len) break;
        auto* pp = makePokemon(data + off, coreLen, calcLen, encoded, fast);
        off += coreLen + calcLen;
        if (pp == nullptr) continue;
        if (static_cast<uint32_t>(placed) < target->fields.m_memberCount) {
            target->ReplaceMember(placed, pp);
        } else if (!target->AddMember(pp)) {
            break;
        }
        placed++;
    }
    if (placed == 0) return 0;
    while (target->fields.m_memberCount > static_cast<uint32_t>(placed)) {
        target->RemoveMember(target->fields.m_memberCount - 1);
    }
    return placed;
}
}  // namespace

void TeamTick() {
    // Share as soon as you're in a lobby, so teammates have your team before it starts.
    uint16_t lobby = GetLobby().id;
    if (lobby == 0 || !IsConnected()) {
        gSharedForLobby = 0;
        return;
    }
    if (gSharedForLobby == lobby) return;
    static uint8_t buf[kMaxTeamBytes];
    size_t n = serializeParty(PlayerWork::get_playerParty(), buf, sizeof(buf));
    if (n == 0) return;
    SendPartyShare(lobby, buf, n);
    gSharedForLobby = lobby;
    Log("Shared your team (%d Pokémon, %d bytes) with your teammates", buf[0], static_cast<int>(n));
}

bool TagBattleOverride(int32_t enemyID0, int32_t* rule, int32_t* enemyID1, int32_t* partnerID) {
    gTagPending = false;
    const Settings& s = GetSettings();
    if (!s.tagBattles || rule == nullptr || enemyID1 == nullptr || partnerID == nullptr) return false;
    uint16_t lobby = 0;
    uint8_t kind = 0;
    uint16_t target = 0;
    if (!GetStartedLobby(lobby, kind, target) || !HasTeammateParty(lobby)) return false;
    if (*partnerID != 0) return false;  // already a story tag battle: leave it alone
    using Dpr::Battle::Logic::BtlRule;
    if (*rule != static_cast<int32_t>(BtlRule::BTL_RULE_SINGLE) && *rule != static_cast<int32_t>(BtlRule::BTL_RULE_DOUBLE))
        return false;
    *rule = static_cast<int32_t>(BtlRule::BTL_RULE_DOUBLE);
    if (*enemyID1 == 0) *enemyID1 = enemyID0;  // the trainer gets a second side so it's 2 vs 2
    // The partner's look: the player-character trainer (Dpr.Trainer.TrainerID.HERO_01 = 487)
    // so your friend shows up as a trainer like you, not as a copy of the leader.
    constexpr int32_t kHeroTrainer = 487;
    *partnerID = s.partnerTrainer > 0 ? s.partnerTrainer : kHeroTrainer;
    gTagPending = true;
    Log("Tag battle: you + teammate vs trainer %d / %d (partner look: trainer %d)", enemyID0, *enemyID1, *partnerID);
    return true;
}

bool TagBattleAfterSetup(void* setupParam) {
    if (!gTagPending) return false;
    gTagPending = false;
    auto* param = static_cast<Dpr::Battle::Logic::BATTLE_SETUP_PARAM::Object*>(setupParam);
    auto* parties = param ? param->fields.party : nullptr;
    if (parties == nullptr || parties->max_length <= static_cast<uint64_t>(kPartnerClient) ||
        parties->m_Items[kPartnerClient] == nullptr) {
        Log("Tag battle: the game didn't make a partner slot, so your teammate's team couldn't join");
        return false;
    }
    static uint8_t buf[kMaxTeamBytes];
    uint16_t from = 0;
    size_t n = CopyTeammateParty(buf, sizeof(buf), from);
    int placed = fillPartnerParty(parties->m_Items[kPartnerClient], buf, n);
    if (placed == 0) {
        Log("Tag battle: couldn't load your teammate's team; the partner keeps the trainer's own team");
        return false;
    }
    Log("Tag battle: %d of player #%d's Pokémon are fighting beside you", placed, from);
    SyncBegin(setupParam, GetLobby().amHost);  // live 2v2: you each choose for your own Pokémon
    return true;
}

}  // namespace coop
