// Player status: which co-op mod build each game runs, and whether it's in a
// battle (and against whom) or watching one.
//
// Every game sends a small status frame to the room (watch frame kind 7,
// passed on by the server like the battle frames, not kept): when it joins,
// whenever its status changes, and every 10 s. From that:
//   - chat warns when someone runs a different build of the co-op mod
//     ("Kshiteesh is on an older co-op mod: press Install / update mods"),
//     or one too old to say (no status from them within 30 s of seeing them);
//   - the Tab panel and name tags show "in battle vs Roark" / "watching Aaroh".
//
// The build number is the GitHub Actions run that built the mod
// (COOP_BUILD_RUN, set by .github/workflows/coop-client.yml); a local build
// is 0 and never warns.
//
// Frame (version 1): u8 1, u8 7, u32 build, u8 state (0 field, 1 battle,
// 2 watching), char text[32] (the opponent, or the player being watched).

#include <cstdio>
#include <cstring>

#include "nn/result.h"
#include "exlaunch.hpp"
#include "nn/os.h"

#include "coop.hpp"

#ifndef COOP_BUILD_RUN
#define COOP_BUILD_RUN 0  // a local build
#endif

namespace coop {

namespace {
constexpr uint8_t kVersion = 1, kKindStatus = 7;
constexpr uint32_t kBuild = COOP_BUILD_RUN;
constexpr uint64_t kResendMs = 10000;
constexpr uint64_t kStaleMs = 35000;      // no status for this long: unknown
constexpr uint64_t kNoStatusWarnMs = 30000;  // in the room this long with no status: old mod
constexpr int kTextLen = 32;
constexpr int kMaxPlayers = 8;

nn::os::MutexType gMutex;
bool gMutexReady = false;

// Yours (set from the game's threads, sent by the network thread).
volatile uint8_t gMyState = 0;
char gMyText[kTextLen] = {};
volatile uint32_t gMySeq = 1;  // bumps on every change
uint32_t gSentSeq = 0;
uint64_t gSentMs = 0;

struct Other {
    uint16_t pid = 0;
    char name[25] = {};
    uint32_t build = 0;
    uint8_t state = 0;
    char text[kTextLen] = {};
    uint64_t lastMs = 0, firstSeenMs = 0;
    bool haveStatus = false, warned = false;
};
Other gOthers[kMaxPlayers];

void ensureMutex() {
    if (!gMutexReady) {
        nn::os::InitializeMutex(&gMutex, false, 0);
        gMutexReady = true;
    }
}

Other* findOther(uint16_t pid, bool create) {
    for (auto& o : gOthers) {
        if (o.pid == pid) return &o;
    }
    if (!create) return nullptr;
    Other* slot = &gOthers[0];
    for (auto& o : gOthers) {
        if (o.pid == 0) {
            slot = &o;
            break;
        }
        if (o.lastMs < slot->lastMs) slot = &o;
    }
    *slot = Other{};
    slot->pid = pid;
    slot->firstSeenMs = NowMs();
    return slot;
}

void warnBuild(Other& o) {
    if (o.warned || kBuild == 0 || o.build == 0 || o.build == kBuild) return;
    o.warned = true;
    char note[200];
    if (o.build < kBuild)
        snprintf(note, sizeof(note), "%s is on an older co-op mod (build %u, you have %u): they should press Install / update mods.",
                 o.name, static_cast<unsigned>(o.build), static_cast<unsigned>(kBuild));
    else
        snprintf(note, sizeof(note), "%s has a newer co-op mod (build %u, you have %u): press Install / update mods in your app.",
                 o.name, static_cast<unsigned>(o.build), static_cast<unsigned>(kBuild));
    ChatPush("", note);
    Log("[status] %s", note);
}
}  // namespace

uint32_t CoopBuild() { return kBuild; }

void SetMyStatus(uint8_t state, const char* text) {
    ensureMutex();
    nn::os::LockMutex(&gMutex);
    bool changed = state != gMyState || strncmp(gMyText, text ? text : "", kTextLen - 1) != 0;
    if (changed) {
        gMyState = state;
        snprintf(gMyText, sizeof(gMyText), "%s", text ? text : "");
        gMySeq = gMySeq + 1;
    }
    nn::os::UnlockMutex(&gMutex);
}

void StatusResend() { gSentSeq = 0; }

void StatusNetTick() {
    ensureMutex();
    uint64_t now = NowMs();
    if (gSentSeq == gMySeq && now - gSentMs < kResendMs) return;
    uint8_t frame[2 + 4 + 1 + kTextLen];
    nn::os::LockMutex(&gMutex);
    frame[0] = kVersion;
    frame[1] = kKindStatus;
    memcpy(frame + 2, &kBuild, 4);
    frame[6] = gMyState;
    memset(frame + 7, 0, kTextLen);
    memcpy(frame + 7, gMyText, strnlen(gMyText, kTextLen - 1));
    uint32_t seq = gMySeq;
    nn::os::UnlockMutex(&gMutex);
    SendWatchFrame(frame, sizeof(frame));
    gSentSeq = seq;
    gSentMs = now;
}

void StatusReceive(uint16_t pid, const char* name, const uint8_t* b, size_t len) {
    if (len < 5) return;
    ensureMutex();
    nn::os::LockMutex(&gMutex);
    Other* o = findOther(pid, true);
    snprintf(o->name, sizeof(o->name), "%s", name);
    memcpy(&o->build, b, 4);
    o->state = b[4];
    size_t tl = len - 5 < static_cast<size_t>(kTextLen - 1) ? len - 5 : kTextLen - 1;
    memcpy(o->text, b + 5, tl);
    o->text[tl] = 0;
    o->lastMs = NowMs();
    o->haveStatus = true;
    warnBuild(*o);
    nn::os::UnlockMutex(&gMutex);
}

// Players in the room who've never sent a status are on a co-op mod from
// before this existed. Called with the roster now and then (main thread).
void StatusCheckRoster(const RosterEntry* roster, int n) {
    ensureMutex();
    uint64_t now = NowMs();
    nn::os::LockMutex(&gMutex);
    for (int i = 0; i < n; i++) {
        if (roster[i].self || roster[i].zone < 0 || roster[i].pid == 0) continue;  // you, or only their app
        Other* o = findOther(roster[i].pid, true);
        snprintf(o->name, sizeof(o->name), "%s", roster[i].name);
        if (o->lastMs == 0) o->lastMs = now;  // keep the slot from being reused right away
        if (!o->haveStatus && !o->warned && now - o->firstSeenMs > kNoStatusWarnMs) {
            o->warned = true;
            char note[160];
            snprintf(note, sizeof(note), "%s's co-op mod is older than yours: they should press Install / update mods.", o->name);
            ChatPush("", note);
            Log("[status] %s", note);
        }
    }
    nn::os::UnlockMutex(&gMutex);
}

bool GetPlayerStatus(uint16_t pid, uint8_t& state, char* text, size_t cap) {
    ensureMutex();
    nn::os::LockMutex(&gMutex);
    bool ok = false;
    if (pid == MyPlayerId()) {
        state = gMyState;
        snprintf(text, cap, "%s", gMyText);
        ok = true;
    } else if (Other* o = findOther(pid, false)) {
        if (o->haveStatus && NowMs() - o->lastMs < kStaleMs) {
            state = o->state;
            snprintf(text, cap, "%s", o->text);
            ok = true;
        }
    }
    nn::os::UnlockMutex(&gMutex);
    return ok;
}

}  // namespace coop
