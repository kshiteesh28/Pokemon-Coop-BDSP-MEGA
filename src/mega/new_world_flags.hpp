#pragma once

// Phase 1: Post-League New World 6-Legendary catch flag tracking & retroactive save sync.
// Design invariants:
//   - Zero dynamic heap allocations (no malloc/new/il2cpp_object_new/String::Create -> zero memory leaks).
//   - Every IL2CPP class, singleton, array pointer, and array index is validated before dereference.
//   - Reentrancy-safe via RAII atomic guard so hooked callbacks can never recurse or deadlock.
//   - Only sets flags when save data is fully loaded (LoadResult::SUCCESS) and boolValues is in-bounds.

#include "externals/DPData/GET_STATUS.h"
#include "externals/FlagWork.h"
#include "externals/FlagWork_Enums.h"
#include "externals/PlayerWork.h"
#include "externals/Pml/PokePara/CoreParam.h"
#include "externals/Pml/PokePara/EggCheckType.h"
#include "externals/Pml/PokeParty.h"

#include <atomic>
#include <cstddef>
#include <cstdint>

namespace newworld {

struct LegendaryFlagSpec {
    uint32_t monsNo;
    FlagWork_Flag caughtFlag;
    FlagWork_Flag briefedFlag;
    FlagWork_Flag learnedTravelFlag;
};

constexpr LegendaryFlagSpec kNewWorldLegendaries[] = {
    { 144U, FlagWork_Flag::FLAG_CAUGHT_ARTICUNO, FlagWork_Flag::FLAG_BRIEFED_ARTICUNO, FlagWork_Flag::FLAG_LEARNED_TRAVEL_ARTICUNO },
    { 145U, FlagWork_Flag::FLAG_CAUGHT_ZAPDOS,   FlagWork_Flag::FLAG_BRIEFED_ZAPDOS,   FlagWork_Flag::FLAG_LEARNED_TRAVEL_ZAPDOS   },
    { 146U, FlagWork_Flag::FLAG_CAUGHT_MOLTRES,  FlagWork_Flag::FLAG_BRIEFED_MOLTRES,  FlagWork_Flag::FLAG_LEARNED_TRAVEL_MOLTRES  },
    { 243U, FlagWork_Flag::FLAG_CAUGHT_RAIKOU,   FlagWork_Flag::FLAG_BRIEFED_RAIKOU,   FlagWork_Flag::FLAG_LEARNED_TRAVEL_RAIKOU   },
    { 244U, FlagWork_Flag::FLAG_CAUGHT_ENTEI,    FlagWork_Flag::FLAG_BRIEFED_ENTEI,    FlagWork_Flag::FLAG_LEARNED_TRAVEL_ENTEI    },
    { 245U, FlagWork_Flag::FLAG_CAUGHT_SUICUNE,  FlagWork_Flag::FLAG_BRIEFED_SUICUNE,  FlagWork_Flag::FLAG_LEARNED_TRAVEL_SUICUNE  },
};

constexpr size_t kNewWorldLegendaryCount =
    sizeof(kNewWorldLegendaries) / sizeof(kNewWorldLegendaries[0]);

constexpr int32_t kNewWorldFlagMin = static_cast<int32_t>(FlagWork_Flag::FLAG_CAUGHT_ARTICUNO);
constexpr int32_t kNewWorldFlagMax = static_cast<int32_t>(FlagWork_Flag::FLAG_LEARNED_TRAVEL_SUICUNE);

constexpr bool isNewWorldFlagInRange(FlagWork_Flag flag) {
    const int32_t id = static_cast<int32_t>(flag);
    return id >= kNewWorldFlagMin && id <= kNewWorldFlagMax;
}

constexpr const LegendaryFlagSpec* findLegendarySpec(uint32_t monsNo) {
    if (monsNo == 0U) {
        return nullptr;
    }
    for (const auto& spec : kNewWorldLegendaries) {
        if (spec.monsNo == monsNo) {
            return &spec;
        }
    }
    return nullptr;
}

constexpr bool validateNewWorldFlagTable() {
    if (kNewWorldLegendaryCount != 6U) return false;
    if (kNewWorldFlagMin <= static_cast<int32_t>(FlagWork_Flag::FLAG_CYRUS_SPEAR_PILLAR)) return false;
    if (kNewWorldFlagMax >= static_cast<int32_t>(FlagWork_Flag::FLAG_END_SAVE_SIZE)) return false;

    for (size_t i = 0; i < kNewWorldLegendaryCount; ++i) {
        const auto& a = kNewWorldLegendaries[i];
        if (a.monsNo == 0U) return false;
        if (!isNewWorldFlagInRange(a.caughtFlag)) return false;
        if (!isNewWorldFlagInRange(a.briefedFlag)) return false;
        if (!isNewWorldFlagInRange(a.learnedTravelFlag)) return false;
        if (a.caughtFlag == a.briefedFlag || a.caughtFlag == a.learnedTravelFlag ||
            a.briefedFlag == a.learnedTravelFlag) {
            return false;
        }
        for (size_t j = i + 1; j < kNewWorldLegendaryCount; ++j) {
            const auto& b = kNewWorldLegendaries[j];
            if (a.monsNo == b.monsNo) return false;
            if (a.caughtFlag == b.caughtFlag || a.briefedFlag == b.briefedFlag ||
                a.learnedTravelFlag == b.learnedTravelFlag) {
                return false;
            }
        }
    }
    return true;
}

static_assert(validateNewWorldFlagTable(), "New World Legendary flag table failed compile-time invariants");
static_assert(static_cast<int32_t>(DPData::GET_STATUS::SEE) == 2, "GET_STATUS::SEE must be 2");
static_assert(static_cast<int32_t>(DPData::GET_STATUS::GET) == 3, "GET_STATUS::GET must be 3");
static_assert(findLegendarySpec(144U) != nullptr && findLegendarySpec(245U) != nullptr);
static_assert(findLegendarySpec(0U) == nullptr && findLegendarySpec(150U) == nullptr);

// RAII reentrancy guard: cannot leak or stay locked on early returns.
struct ScopedAtomicLock {
    std::atomic<bool>& flag;
    bool acquired;

    explicit ScopedAtomicLock(std::atomic<bool>& f) noexcept
        : flag(f), acquired(!f.exchange(true, std::memory_order_acq_rel)) {}

    ~ScopedAtomicLock() noexcept {
        if (acquired) {
            flag.store(false, std::memory_order_release);
        }
    }

    ScopedAtomicLock(const ScopedAtomicLock&) = delete;
    ScopedAtomicLock& operator=(const ScopedAtomicLock&) = delete;
};

inline std::atomic<bool> gFlagOpInProgress{false};
inline std::atomic<const void*> gLastSyncedBoolValues{nullptr};

// Verifies PlayerWork, FlagWork, loaded save state, and boolValues array bounds before any flag I/O.
inline bool isFlagWorkReady(PlayerWork::Object** outPw = nullptr,
                            const void** outBoolValuesPtr = nullptr) noexcept {
    auto* pwClass = PlayerWork::getClass();
    if (pwClass == nullptr) {
        return false;
    }
    pwClass->initIfNeeded();

    if (*PlayerWork::Method$PlayerWork_get_instance == nullptr) {
        return false;
    }

    auto* pw = PlayerWork::get_instance();
    if (pw == nullptr) {
        return false;
    }
    if (pw->fields._loadResult != PlayerWork::LoadResult::SUCCESS) {
        return false;
    }

    auto* boolValues = pw->fields._saveData.fields.boolValues;
    if (boolValues == nullptr) {
        return false;
    }
    if (boolValues->max_length <= static_cast<uint64_t>(kNewWorldFlagMax)) {
        return false;
    }

    if (outPw != nullptr) {
        *outPw = pw;
    }
    if (outBoolValuesPtr != nullptr) {
        *outBoolValuesPtr = static_cast<const void*>(boolValues);
    }
    return true;
}

// Idempotent, bounds-checked FlagWork write restricted strictly to New World flags (3500-3518).
inline bool safeSetNewWorldFlag(FlagWork_Flag flag) noexcept {
    if (!isNewWorldFlagInRange(flag)) {
        return false;
    }
    if (!isFlagWorkReady()) {
        return false;
    }
    if (!FlagWork::GetFlag(flag)) {
        FlagWork::SetFlag(flag, true);
    }
    return true;
}

// Called from the chained ZukanWork$$SetPoke hook on every Pokédex registration.
// Strictly ignores SEEN / UWASA / NONE; sets the matching catch flag ONLY on GET_STATUS::GET.
inline void onPokemonCaught(uint32_t monsNo, DPData::GET_STATUS status) noexcept {
    if (status != DPData::GET_STATUS::GET) {
        return;
    }
    const auto* spec = findLegendarySpec(monsNo);
    if (spec == nullptr) {
        return;
    }
    ScopedAtomicLock lock(gFlagOpInProgress);
    if (!lock.acquired) {
        return;
    }
    safeSetNewWorldFlag(spec->caughtFlag);
}

// One-time-per-loaded-save retroactive backfill for players who already caught one of the 6
// Legendaries before installing this update (or received one via PC/party injection).
// Re-runs automatically if a different save is loaded (detected via boolValues pointer change).
inline void syncRetroactiveFlagsIfNeeded() noexcept {
    PlayerWork::Object* pw = nullptr;
    const void* boolValuesPtr = nullptr;
    if (!isFlagWorkReady(&pw, &boolValuesPtr) || pw == nullptr || boolValuesPtr == nullptr) {
        return;
    }
    if (gLastSyncedBoolValues.load(std::memory_order_acquire) == boolValuesPtr) {
        return;
    }

    ScopedAtomicLock lock(gFlagOpInProgress);
    if (!lock.acquired) {
        return;
    }
    if (gLastSyncedBoolValues.load(std::memory_order_acquire) == boolValuesPtr) {
        return;
    }

    // Pass 1: Pokédex (read directly from validated _saveData.zukanData.get_status, zero ABI risk).
    if (auto* getStatusArr = pw->fields._saveData.fields.zukanData.fields.get_status;
        getStatusArr != nullptr) {
        const uint64_t statusLen = getStatusArr->max_length;
        for (const auto& spec : kNewWorldLegendaries) {
            const uint64_t idx = static_cast<uint64_t>(spec.monsNo - 1U);
            if (idx < statusLen && getStatusArr->m_Items[idx] == DPData::GET_STATUS::GET) {
                if (!FlagWork::GetFlag(spec.caughtFlag)) {
                    FlagWork::SetFlag(spec.caughtFlag, true);
                }
            }
        }
    }

    // Pass 2: Active Party (read directly from validated pw->_playerParty) with null/bounds/Egg checks.
    if (auto* party = pw->fields._playerParty;
        party != nullptr && party->fields.m_member != nullptr) {
        const uint32_t rawCount = party->fields.m_memberCount;
        const uint64_t arrLen = party->fields.m_member->max_length;
        for (uint32_t i = 0U; i < rawCount && i < 6U && static_cast<uint64_t>(i) < arrLen; ++i) {
            auto* member = reinterpret_cast<Pml::PokePara::CoreParam::Object*>(
                party->GetMemberPointer(i));
            if (member == nullptr || member->IsNull()) {
                continue;
            }
            if (member->IsEgg(Pml::PokePara::EggCheckType::BOTH_EGG)) {
                continue;
            }
            const int32_t monsNo = member->GetMonsNo();
            if (monsNo <= 0) {
                continue;
            }
            if (const auto* spec = findLegendarySpec(static_cast<uint32_t>(monsNo));
                spec != nullptr && !FlagWork::GetFlag(spec->caughtFlag)) {
                FlagWork::SetFlag(spec->caughtFlag, true);
            }
        }
    }

    gLastSyncedBoolValues.store(boolValuesPtr, std::memory_order_release);
}

} // namespace newworld
