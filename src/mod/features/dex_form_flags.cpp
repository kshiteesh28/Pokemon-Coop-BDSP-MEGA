#include "exlaunch.hpp"

#include "externals/FlagWork.h"
#include "externals/FlagWork_Enums.h"
#include "externals/PlayerWork.h"
#include "externals/Pml/Sex.h"
#include "externals/ZukanWork.h"

#include "save/save.h"

namespace {
inline void SetBoolArraySafe(System::Boolean_array* arr, uint64_t idx, bool value) {
    if (arr != nullptr && idx < arr->max_length) {
        arr->m_Items[idx] = value;
    }
}

inline void SetNewWorldLegendaryCatchFlagSafe(uint32_t monsno, DPData::GET_STATUS get) {
    if (get != DPData::GET_STATUS::GET) {
        return;
    }
    FlagWork_Flag targetFlag;
    switch (monsno) {
        case 144U: targetFlag = FlagWork_Flag::FLAG_CAUGHT_ARTICUNO; break;
        case 145U: targetFlag = FlagWork_Flag::FLAG_CAUGHT_ZAPDOS;   break;
        case 146U: targetFlag = FlagWork_Flag::FLAG_CAUGHT_MOLTRES;  break;
        case 243U: targetFlag = FlagWork_Flag::FLAG_CAUGHT_RAIKOU;   break;
        case 244U: targetFlag = FlagWork_Flag::FLAG_CAUGHT_ENTEI;    break;
        case 245U: targetFlag = FlagWork_Flag::FLAG_CAUGHT_SUICUNE;  break;
        default: return;
    }
    auto* pw = PlayerWork::get_instance();
    if (pw == nullptr || pw->fields._loadResult != PlayerWork::LoadResult::SUCCESS) {
        return;
    }
    auto* boolValues = pw->fields._saveData.fields.boolValues;
    if (boolValues == nullptr ||
        boolValues->max_length <= static_cast<uint64_t>(FlagWork_Flag::FLAG_LEARNED_TRAVEL_SUICUNE)) {
        return;
    }
    if (auto* fwClass = FlagWork::getClass(); fwClass != nullptr) {
        fwClass->initIfNeeded();
        if (!FlagWork::GetFlag(targetFlag)) {
            FlagWork::SetFlag(targetFlag, true);
        }
    }
}
} // namespace

void SetCaughtFlags(DPData::ZUKAN_WORK::Object* zukanData, uint32_t monsno, Pml::Sex sex, int32_t form, bool color, bool isGet) {
    if (zukanData == nullptr || monsno == 0 || monsno > DexSize) {
        return;
    }
    const uint64_t idx = static_cast<uint64_t>(monsno - 1);

    switch (sex)
    {
        case Pml::Sex::MALE:
            if (color)
                SetBoolArraySafe(zukanData->fields.male_color_flag, idx, isGet);
            else
                SetBoolArraySafe(zukanData->fields.male_flag, idx, isGet);
            break;

        case Pml::Sex::FEMALE:
            if (color)
                SetBoolArraySafe(zukanData->fields.female_color_flag, idx, isGet);
            else
                SetBoolArraySafe(zukanData->fields.female_flag, idx, isGet);
            break;

        case Pml::Sex::UNKNOWN:
            if (color)
            {
                SetBoolArraySafe(zukanData->fields.male_color_flag, idx, isGet);
                SetBoolArraySafe(zukanData->fields.female_color_flag, idx, isGet);
            }
            else
            {
                SetBoolArraySafe(zukanData->fields.male_flag, idx, isGet);
                SetBoolArraySafe(zukanData->fields.female_flag, idx, isGet);
            }
            break;

        default:
            break;
    }

    if (auto* customSave = getCustomSaveData(); customSave != nullptr) {
        customSave->dexForms.elements[idx].setFlag(form, color, isGet);
    }
}

HOOK_DEFINE_REPLACE(ZukanWork$$SetPoke) {
    static void Callback(uint32_t monsno, DPData::GET_STATUS get, Pml::Sex sex, int32_t form, bool color) {
        system_load_typeinfo(0xac82);
        if (auto* pwCls = PlayerWork::getClass(); pwCls != nullptr) {
            pwCls->initIfNeeded();
        }
        if (auto* zwCls = ZukanWork::getClass(); zwCls != nullptr) {
            zwCls->initIfNeeded();
        }

        if (monsno == 0 || monsno > DexSize)
            return;

        auto zukanData = PlayerWork::get_zukan();
        if (zukanData == nullptr)
            return;

        const uint64_t idx = static_cast<uint64_t>(monsno - 1);
        if (zukanData->fields.get_status != nullptr && idx < zukanData->fields.get_status->max_length) {
            if (zukanData->fields.get_status->m_Items[idx] <= get)
                zukanData->fields.get_status->m_Items[idx] = get;
        }

        SetCaughtFlags(zukanData, monsno, sex, form, color, true);

        PlayerWork::set_zukan(zukanData);
        SetNewWorldLegendaryCatchFlagSafe(monsno, get);
    }
};

HOOK_DEFINE_REPLACE(ZukanWork$$IsGet) {
    static bool Callback(uint32_t monsno, Pml::Sex sex, int32_t form, bool color) {
        if (monsno == 0 || monsno > DexSize)
            return false;

        auto* customSave = getCustomSaveData();
        if (customSave == nullptr)
            return false;

        return customSave->dexForms.elements[monsno-1].getFlag(form, color);
    }
};

HOOK_DEFINE_REPLACE(ZukanWork$$DebugSet) {
    static void Callback(uint32_t monsno, DPData::GET_STATUS get, Pml::Sex sex, int32_t form, bool color, bool isGet) {
        system_load_typeinfo(0xac6f);
        if (auto* pwCls = PlayerWork::getClass(); pwCls != nullptr) {
            pwCls->initIfNeeded();
        }
        if (auto* zwCls = ZukanWork::getClass(); zwCls != nullptr) {
            zwCls->initIfNeeded();
        }

        if (monsno == 0 || monsno > DexSize)
            return;

        auto zukanData = PlayerWork::get_zukan();
        if (zukanData == nullptr)
            return;

        const uint64_t idx = static_cast<uint64_t>(monsno - 1);
        if (zukanData->fields.get_status != nullptr && idx < zukanData->fields.get_status->max_length) {
            zukanData->fields.get_status->m_Items[idx] = get;
        }

        SetCaughtFlags(zukanData, monsno, sex, form, color, isGet);

        PlayerWork::set_zukan(zukanData);
        if (isGet) {
            SetNewWorldLegendaryCatchFlagSafe(monsno, get);
        }
    }
};

void exl_dex_form_flags_main() {
    ZukanWork$$SetPoke::InstallAtOffset(0x017dbce0);
    ZukanWork$$IsGet::InstallAtOffset(0x017dcc90);
    ZukanWork$$DebugSet::InstallAtOffset(0x017dd7e0);
}
