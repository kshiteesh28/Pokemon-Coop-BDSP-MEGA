using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace PatchNewWorld;

internal static class Program
{
    private const string RepoRoot = "/Users/kshiteesh/Developer/Pokemon-mod-coop/Pokemon-Coop-version";
    private const string DeltaAssetDir = RepoRoot + "/romfs-delta/Data/StreamingAssets/AssetAssistant";
    private const string RomfsAssetDir = RepoRoot + "/romfs/Data/StreamingAssets/AssetAssistant";
    private const string DeltaDprDir = DeltaAssetDir + "/Dpr";
    private const string DeltaMsgPath = DeltaAssetDir + "/Message/english";

    // Verified collision-free persistent FlagWork_Flag range (3500-3520)
    private const int FlagCaughtBase = 3500;       // 3500..3505 (Articuno..Suicune)
    private const int FlagBriefedBase = 3506;      // 3506..3511 (Articuno..Suicune)
    private const int FlagRowanCalled = 3512;      // Twinleaf doorstep summon seen
    private const int FlagLearnedBase = 3513;      // 3513..3518 (Articuno..Suicune)
    private const int FlagRowanNpcHide = 3519;     // Hide flag for T01_NW_DOCTOR walk-in NPC
    private const int FlagRowanNoneHint = 3520;    // One-time Sandgem Lab hint when 0/6 Legendaries caught

    // Verified free FlagWork_Work slot (< 500, unused across all ev_script & StopData)
    private const int WorkT01Trigger = 490;

    // Standard BDSP temp works
    private const int ScwkTemp0 = 238;
    private const int ScwkTemp1 = 239;
    private const int ScwkAnswer = 246;

    // New World MVP map: Flower Paradise (D18, zone 285)
    private const int NewWorldZoneId = 285;
    // Sandgem Town exterior (T02, zone 429) safe return coordinate beside T02_BOY1 (187, 855)
    private const int ReturnZoneId = 429;
    private const float ReturnX = 186f;
    private const float ReturnY = 855f;

    private sealed record GuideSpec(
        int Index,
        string Slug,
        string LegendaryName,
        int MonsNo,
        string GuideTitle,
        string LocationName,
        string PlaceDataAsset,
        int ZoneId,
        string EvScriptAsset,
        int GfxId,
        float NpcX,
        float NpcY,
        int NpcH,
        float LandX,
        float LandY,
        int LandDir,
        string LandingAreaName,
        string RowanBriefingMsg,
        string TeachMsg,
        string ReadyPromptMsg
    );

    private sealed record WildPokeSpec(
        string Slug,
        string Name,
        int MonsNo,
        int Level,
        int GfxId,
        float X,
        float Y,
        string CryMsg
    );

    private static readonly GuideSpec[] Guides =
    {
        new(
            0, "articuno", "Articuno", 144, "Frost Guide", "Lake Acuity",
            "PlaceData_D29R0101", 329, "d29r0101", 134, 17f, 46f, 1,
            906f, 201f, 0, "North-West Frost Clearing",
            "I see you've caught Articuno! Its glacial wings open a high-altitude slipstream above Lake Acuity. Travel to Lake Acuity with Articuno in your party and speak with the Frost Guide there.",
            "So you're the Trainer who bonded with Articuno! Watch closely—hold steady as Articuno's icy tailwind wraps around you, and let the glacial slipstream carry you across the sky!",
            "Articuno is ready to soar! Shall we ride the Glacial Slipstream to the New World's Frost Clearing?"
        ),
        new(
            1, "zapdos", "Zapdos", 145, "Storm Guide", "Valley Windworks",
            "PlaceData_A03", 197, "d02", 49, 244f, 655f, 5,
            916f, 201f, 0, "North-East Storm Ridge",
            "You've captured Zapdos! The turbines at Valley Windworks are resonating with its thunderheads. Bring Zapdos in your party to Valley Windworks and meet the Storm Guide.",
            "Incredible—Zapdos's static is crackling through the wind! Channel its voltage with the turbine updraft, and it will rocket you straight through the storm clouds to the New World!",
            "The thunderheads are gathering for Zapdos! Ready to ride the Storm Updraft to the New World's Storm Ridge?"
        ),
        new(
            2, "moltres", "Moltres", 146, "Flame Guide", "Survival Area",
            "PlaceData_A14", 473, "t07", 44, 807f, 462f, 10,
            916f, 207f, 2, "East Ember Overlook",
            "You've caught Moltres! A blazing thermal column has opened near the Survival Area. Take Moltres in your party to the Survival Area and seek out the Flame Guide.",
            "That radiant heat can only belong to Moltres! Let its embers lift a soaring thermal around you—keep your balance as the golden flame carries you across the horizon!",
            "Moltres's flames are burning bright! Ready to ride the Solar Thermal to the New World's Ember Overlook?"
        ),
        new(
            3, "raikou", "Raikou", 243, "Thunder Guide", "Sunyshore City",
            "PlaceData_A08", 142, "c08", 61, 884f, 770f, 5,
            915f, 211f, 1, "South-East Thunder Meadow",
            "You've bonded with Raikou! Its thundercloud stride resonates with the solar pathways of Sunyshore City. Bring Raikou in your party to Sunyshore City and speak with the Thunder Guide.",
            "Whoa, Raikou's lightning is surging right through the walkway! Match its rhythm as it leaps from bolt to bolt—its Lightning Dash will carry you across the sea in a flash!",
            "Raikou is pawing the ground with sparks! Ready to launch the Lightning Dash to the New World's Thunder Meadow?"
        ),
        new(
            4, "entei", "Entei", 244, "Ember Guide", "Fuego Ironworks",
            "PlaceData_A03", 201, "d04", 97, 184f, 595f, 7,
            907f, 211f, 1, "South-West Volcanic Rim",
            "You've caught Entei! Magmatic tremors outside Fuego Ironworks are answering its roar. Travel outside Fuego Ironworks with Entei in your party and meet the Ember Guide.",
            "Feel the ground rumble—that's Entei's volcanic power! Brace yourself and ride the molten shockwave as Entei charges straight through the rift into the New World!",
            "Entei's roar is shaking the ridge! Ready to ride the Volcanic Surge to the New World's Volcanic Rim?"
        ),
        new(
            5, "suicune", "Suicune", 245, "Aurora Guide", "Lake Verity",
            "PlaceData_D27R0101", 323, "d27r0101", 108, 47f, 44f, 0,
            906f, 207f, 3, "West Aurora Shore",
            "You've caught Suicune! A shimmering north-wind mist has settled over Lake Verity. Bring Suicune in your party to Lake Verity and speak with the Aurora Guide.",
            "The lake waters just turned crystal clear—Suicune is here! Step lightly onto the north-wind mist as Suicune glides across the water and carries you to the New World!",
            "The north wind is calling to Suicune! Ready to ride the Aurora Glide to the New World's Aurora Shore?"
        ),
    };

    private static readonly WildPokeSpec[] NewWorldWildPokemon =
    {
        new("dragonite", "Dragonite", 149, 64, 1490000, 914f, 203f, "A wild Dragonite descended from the New World skies!"),
        new("tyranitar", "Tyranitar", 248, 64, 2480000, 908f, 203f, "A wild Tyranitar shook the meadow with a fierce roar!"),
        new("metagross", "Metagross", 376, 65, 3760000, 915f, 205f, "A wild Metagross locked onto you with gleaming eyes!"),
        new("garchomp",  "Garchomp",  445, 65, 4450000, 907f, 205f, "A wild Garchomp darted out from the tall blossoms!"),
        new("lucario",   "Lucario",   448, 62, 4480000, 914f, 210f, "A wild Lucario sensed your aura and stepped forward to battle!"),
        new("milotic",   "Milotic",   350, 62, 3500000, 908f, 210f, "A wild Milotic rose gracefully from the glistening flora!"),
    };

    private static int FloatBits(float v) => BitConverter.SingleToInt32Bits(v);

    private static AssetTypeValueField MakeArg(AssetTypeValueField argArray, int argType, int data)
    {
        var a = ValueBuilder.DefaultValueFieldFromArrayTemplate(argArray);
        a["argType"].AsInt = argType;
        a["data"].AsInt = data;
        return a;
    }

    private static AssetTypeValueField MakeCmd(AssetTypeValueField cmdsArray, params (int argType, int data)[] args)
    {
        var cmd = ValueBuilder.DefaultValueFieldFromArrayTemplate(cmdsArray);
        var argArr = cmd["Arg.Array"];
        argArr.Children.Clear();
        foreach (var (t, d) in args)
            argArr.Children.Add(MakeArg(argArr, t, d));
        return cmd;
    }

    private static int EnsureString(AssetTypeValueField strListArr, string s)
    {
        for (int i = 0; i < strListArr.Children.Count; i++)
            if (strListArr.Children[i].AsString == s)
                return i;
        var elem = ValueBuilder.DefaultValueFieldFromArrayTemplate(strListArr);
        elem.AsString = s;
        strListArr.Children.Add(elem);
        return strListArr.Children.Count - 1;
    }

    private static AssetTypeValueField CreateOrReplaceScript(AssetTypeValueField scripts, string label)
    {
        scripts.Children.RemoveAll(s => s["Label"].AsString == label);
        var sc = ValueBuilder.DefaultValueFieldFromArrayTemplate(scripts);
        sc["Label"].AsString = label;
        sc["Commands.Array"].Children.Clear();
        scripts.Children.Add(sc);
        return sc;
    }

    private static void SaveBundleLz4(AssetsManager am, BundleFileInstance bun, AssetsFile file, string outPath)
    {
        string tmp = outPath + ".tmp";
        string tmpLz4 = outPath + ".lz4";
        bun.file.BlockAndDirInfo.DirectoryInfos[0].SetNewData(file);
        using (var w = new AssetsFileWriter(tmp))
            bun.file.Write(w);
        am.UnloadAll(true);

        var packBun = new AssetBundleFile();
        using (var r = new AssetsFileReader(tmp))
        {
            packBun.Read(r);
            using var cw = new AssetsFileWriter(tmpLz4);
            packBun.Pack(cw, AssetBundleCompressionType.LZ4);
        }
        File.Delete(tmp);
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        File.Move(tmpLz4, outPath, true);
    }

    private static Dictionary<string, string> BuildAllMessages()
    {
        var msgs = new Dictionary<string, string>
        {
            // Twinleaf Town post-League doorstep visit by Professor Rowan in person
            ["00_msg_newworld_t01_summon"] =
                "Ah, there you are! Congratulations on conquering the Pokémon League! Please come to my laboratory in Sandgem Town right away—I've discovered a passage to a New World tied to the Legendary Pokémon!",

            // Professor Rowan Sandgem Lab personalized briefing
            ["00_msg_newworld_rowan_intro"] =
                "Ah, welcome! Since your triumph at the Pokémon League, ancient resonance currents have awakened across Sinnoh. Beyond the horizon lies a New World—and each Legendary Pokémon opens its own unique arrival point there!",
            ["00_msg_newworld_rowan_outro"] =
                "Head to the location I mentioned with your Legendary Pokémon in your party. A Guide waiting there will teach you how to travel across to the New World!",
            ["00_msg_newworld_rowan_review_ask"] =
                "Would you like me to review the New World departure locations for the Legendary Pokémon you've caught?",
            ["00_msg_newworld_rowan_none_yet"] =
                "Hmm... Strange resonance currents from a New World are stirring across Sinnoh, though you haven't caught Articuno, Zapdos, Moltres, Raikou, Entei, or Suicune yet. Return to me once you've caught one of them!",

            // Generic Guide NPC pre-League / farewell
            ["00_msg_newworld_guide_preleague"] =
                "The air here hums with an ancient current leading to a New World... Come back once you've conquered the Pokémon League and spoken with Professor Rowan!",
            ["00_msg_newworld_guide_cancel"] =
                "No rush at all. Come speak with me whenever you're ready to travel to the New World!",

            // New World Hub (D18) NPCs
            ["00_msg_newworld_nurse_welcome"] =
                "Welcome to the New World Field Camp! Let me restore your Pokémon to full health right away.",
            ["00_msg_newworld_nurse_done"] =
                "Your Pokémon are fighting fit! Stay safe exploring the New World meadows!",
            ["00_msg_newworld_return_ask"] =
                "I'm the Sinnoh Return Guide! Ready to ride the resonance current back to Sandgem Town in Sinnoh?",
            ["00_msg_newworld_return_cancel"] =
                "Got it! Enjoy exploring the New World—I'll be right here whenever you want to head back to Sinnoh.",
            ["00_msg_newworld_researcher"] =
                "Fascinating, isn't it? Depending on which Legendary Pokémon brought you here, you land at a different rim of this New World sanctuary—and all six paths converge right here at camp!",
            ["00_msg_newworld_explorer"] =
                "Watch your step in the meadows around camp! Powerful wild Pokémon like Dragonite, Tyranitar, Metagross, and Garchomp roam freely here. Nurse Joy can heal your team anytime!",
        };

        foreach (var g in Guides)
        {
            msgs[$"00_msg_newworld_rowan_{g.Slug}"] = g.RowanBriefingMsg;
            msgs[$"00_msg_newworld_need_{g.Slug}"] =
                $"I'm the {g.GuideTitle}! To cross into the New World from {g.LocationName}, you need {g.LegendaryName} in your active party. Bring {g.LegendaryName} along and talk to me again!";
            msgs[$"00_msg_newworld_teach_{g.Slug}"] = g.TeachMsg;
            msgs[$"00_msg_newworld_prompt_{g.Slug}"] = g.ReadyPromptMsg;
        }

        foreach (var w in NewWorldWildPokemon)
        {
            msgs[$"00_msg_newworld_wild_{w.Slug}"] = w.CryMsg;
        }

        return msgs;
    }

    private static List<string> WrapDialogueLines(string text, int maxCharsPerLine = 44)
    {
        var lines = new List<string>();
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string cur = "";
        foreach (var w in words)
        {
            if (cur.Length == 0)
                cur = w;
            else if (cur.Length + 1 + w.Length <= maxCharsPerLine)
                cur += " " + w;
            else
            {
                lines.Add(cur);
                cur = w;
            }
        }
        if (cur.Length > 0)
            lines.Add(cur);
        if (lines.Count == 0)
            lines.Add(" ");
        return lines;
    }

    private static void PatchMessageEnglish(Dictionary<string, string> msgs)
    {
        var am = new AssetsManager();
        var bun = am.LoadBundleFile(DeltaMsgPath, true);
        var inst = am.LoadAssetsFileFromBundle(bun, 0, false);

        bool patched = false;
        foreach (var info in inst.file.GetAssetsOfType(AssetClassID.MonoBehaviour))
        {
            var bf = am.GetBaseField(inst, info);
            if (bf["m_Name"].AsString != "english_dp_scenario3") continue;

            var arr = bf["labelDataArray.Array"];
            arr.Children.RemoveAll(e => e["labelName"].AsString.StartsWith("00_msg_newworld_"));

            // Use entry[0] (standard 54pt maxWidth=1080 vanilla dialogue) as template
            var template = arr.Children[0];
            foreach (var kv in msgs)
            {
                int idx = arr.Children.Count;
                var clone = template.Clone();
                clone["labelIndex"].AsInt = idx;
                clone["arrayIndex"].AsInt = idx;
                clone["labelName"].AsString = kv.Key;
                clone["styleInfo"]["styleIndex"].AsInt = 0;
                clone["styleInfo"]["colorIndex"].AsInt = -1;
                clone["styleInfo"]["fontSize"].AsInt = 54;
                clone["styleInfo"]["maxWidth"].AsInt = 1080;
                clone["styleInfo"]["controlID"].AsInt = 0;
                clone["tagDataArray.Array"].Children.Clear();

                var wordArr = clone["wordDataArray.Array"];
                wordArr.Children.Clear();
                var lines = WrapDialogueLines(kv.Value, 44);
                for (int i = 0; i < lines.Count; i++)
                {
                    var wd = ValueBuilder.DefaultValueFieldFromArrayTemplate(wordArr);
                    bool isLast = (i == lines.Count - 1);
                    // BDSP WordData: eventID=1 newline, eventID=3 page scroll, eventID=7 message end
                    wd["patternID"].AsInt = isLast ? 0 : 7;
                    wd["eventID"].AsInt = isLast ? 7 : ((i % 2 == 0) ? 1 : 3);
                    wd["tagIndex"].AsInt = -1;
                    wd["tagValue"].AsFloat = 0f;
                    wd["str"].AsString = lines[i];
                    wd["strWidth"].AsFloat = lines[i].Length * 13.5f;
                    wordArr.Children.Add(wd);
                }
                arr.Children.Add(clone);
            }

            info.SetNewData(bf);
            patched = true;
            break;
        }
        if (!patched)
            throw new InvalidOperationException("english_dp_scenario3 not found in Message/english!");

        SaveBundleLz4(am, bun, inst.file, DeltaMsgPath);
        Console.WriteLine($"Injected {msgs.Count} New World dialogue labels into Message/english (54pt multi-page).");
    }

    private static AssetTypeValueField MakePlaceNpc(
        AssetTypeValueField arr, string id, int zoneId, int gfxId,
        float x, float y, int heightLayer, string talkLabel, int rotation = 0)
    {
        var npc = ValueBuilder.DefaultValueFieldFromArrayTemplate(arr);
        npc["ID"].AsString = id;
        npc["zoneID"].AsInt = zoneId;
        npc["TrainerID"].AsInt = 0;
        npc["ObjectGraphicIndex"].AsInt = gfxId;
        npc["ColorIndex"].AsInt = 0;
        npc["Position.x"].AsFloat = x;
        npc["Position.y"].AsFloat = y;
        npc["HeightLayer"].AsInt = heightLayer;
        npc["HeightIgnore"].AsByte = 0;
        npc["Size.x"].AsFloat = 0.0f;
        npc["Size.y"].AsFloat = 0.0f;
        npc["Rotation"].AsInt = rotation;
        npc["MoveLimit.x"].AsFloat = 0.0f;
        npc["MoveLimit.y"].AsFloat = 0.0f;
        npc["EventType"].AsInt = 0;
        npc["MoveCode"].AsInt = 0;
        npc["MoveParam0"].AsInt = 0;
        npc["MoveParam1"].AsInt = 0;
        npc["MoveParam2"].AsInt = 0;
        npc["TalkLabel"].AsString = talkLabel;
        npc["ContactLabel"].AsString = "";
        npc["Work"].AsInt = 4000;
        npc["Dowsing"].AsInt = 0;
        npc["LoadFirst"].AsByte = 0;
        npc["DoNotLoad"].AsInt = 4000;
        npc["TalkToRange"].AsFloat = 1.5f;
        npc["TalkToSize.x"].AsFloat = 0.0f;
        npc["TalkToSize.y"].AsFloat = 0.0f;
        npc["TalkBit"].AsInt = 15;
        return npc;
    }

    private static void PatchMasterdatas()
    {
        string mdPath = Path.Combine(DeltaDprDir, "masterdatas");
        var am = new AssetsManager();
        var bun = am.LoadBundleFile(mdPath, true);
        var inst = am.LoadAssetsFileFromBundle(bun, 0, false);

        var guidesByAsset = Guides.GroupBy(g => g.PlaceDataAsset).ToDictionary(g => g.Key, g => g.ToList());
        bool patchedStopT01 = false;
        bool patchedRowanNpc = false;
        int placedGuides = 0;
        bool patchedD18 = false;
        bool patchedA08D18 = false;

        foreach (var info in inst.file.GetAssetsOfType(AssetClassID.MonoBehaviour))
        {
            var bf = am.GetBaseField(inst, info);
            string name = bf["m_Name"].AsString;

            // 1. Twinleaf Town post-League doorstep trigger in StopData_A01 (exact tile outside player's front door)
            if (name == "StopData_A01")
            {
                var arr = bf["Data.Array"];
                arr.Children.RemoveAll(e => e["ID"].AsString == "SCRID_POS_T01_NEWWORLD");
                var stop = ValueBuilder.DefaultValueFieldFromArrayTemplate(arr);
                stop["ID"].AsString = "SCRID_POS_T01_NEWWORLD";
                stop["Position.x"].AsFloat = 116f;
                stop["Position.y"].AsFloat = 886f;
                stop["HeightLayer"].AsInt = 1;
                stop["Size.x"].AsFloat = 1f;
                stop["Size.y"].AsFloat = 1f;
                stop["ContactLabel"].AsString = "pos_t01_newworld_call";
                stop["Param"].AsInt = 1;
                stop["Work"].AsInt = WorkT01Trigger;
                arr.Children.Add(stop);
                info.SetNewData(bf);
                patchedStopT01 = true;
                continue;
            }

            if (!name.StartsWith("PlaceData")) continue;
            var pArr = bf["Data.Array"];
            if (pArr.IsDummy) continue;

            // Clean prior New World entries for idempotency
            int removed = pArr.Children.RemoveAll(e =>
                e["ID"].AsString == "T01_NW_DOCTOR" ||
                e["ID"].AsString.StartsWith("NW_GUIDE_") ||
                e["ID"].AsString.StartsWith("D18_NW_"));
            bool dirty = removed > 0;

            // 1b. Professor Rowan walk-in NPC in Twinleaf Town (PlaceData_A01, hidden via FlagRowanNpcHide)
            if (name == "PlaceData_A01")
            {
                var rowanNpc = MakePlaceNpc(pArr, "T01_NW_DOCTOR", 422, 147, 112f, 880f, 1, "");
                rowanNpc["Work"].AsInt = FlagRowanNpcHide;
                pArr.Children.Add(rowanNpc);
                patchedRowanNpc = true;
                dirty = true;
            }

            // 2. Place 6 Sinnoh Departure Guide NPCs
            if (guidesByAsset.TryGetValue(name, out var specs))
            {
                foreach (var g in specs)
                {
                    pArr.Children.Add(MakePlaceNpc(
                        pArr, $"NW_GUIDE_{g.Slug.ToUpperInvariant()}", g.ZoneId, g.GfxId,
                        g.NpcX, g.NpcY, g.NpcH, $"ev_nw_guide_{g.Slug}"));
                    placedGuides++;
                    dirty = true;
                }
            }

            // 3. Populate New World (D18, zone 285) in BOTH PlaceData_D18 (h=0) and PlaceData_A08 (h=10)
            if (name == "PlaceData_D18" || name == "PlaceData_A08")
            {
                int h = name == "PlaceData_A08" ? 10 : 0;
                pArr.Children.Add(MakePlaceNpc(pArr, "D18_NW_NURSE",      NewWorldZoneId, 103, 910f, 206f, h, "ev_d18_nw_nurse"));
                pArr.Children.Add(MakePlaceNpc(pArr, "D18_NW_RETURN",     NewWorldZoneId, 148, 912f, 206f, h, "ev_d18_nw_return"));
                pArr.Children.Add(MakePlaceNpc(pArr, "D18_NW_RESEARCHER", NewWorldZoneId, 146, 909f, 209f, h, "ev_d18_nw_researcher"));
                pArr.Children.Add(MakePlaceNpc(pArr, "D18_NW_EXPLORER",   NewWorldZoneId, 53,  913f, 209f, h, "ev_d18_nw_explorer"));

                foreach (var w in NewWorldWildPokemon)
                {
                    pArr.Children.Add(MakePlaceNpc(
                        pArr, $"D18_NW_WILD_{w.Slug.ToUpperInvariant()}", NewWorldZoneId, w.GfxId,
                        w.X, w.Y, h, $"ev_d18_nw_wild_{w.Slug}"));
                }
                dirty = true;
                if (name == "PlaceData_D18") patchedD18 = true;
                if (name == "PlaceData_A08") patchedA08D18 = true;
            }

            if (dirty) info.SetNewData(bf);
        }

        if (!patchedStopT01 || !patchedRowanNpc || placedGuides != Guides.Length || !patchedD18 || !patchedA08D18)
            throw new InvalidOperationException(
                $"masterdatas patch incomplete: stopT01={patchedStopT01}, rowanNpc={patchedRowanNpc}, guides={placedGuides}/{Guides.Length}, d18={patchedD18}, a08={patchedA08D18}");

        SaveBundleLz4(am, bun, inst.file, mdPath);
        Console.WriteLine($"Patched masterdatas: Twinleaf trigger + {placedGuides} Guide NPCs + New World Hub (4 NPCs + {NewWorldWildPokemon.Length} wild Pokémon).");
    }

    private static void PatchEvScript()
    {
        string evPath = Path.Combine(DeltaDprDir, "ev_script");
        var am = new AssetsManager();
        var bun = am.LoadBundleFile(evPath, true);
        var inst = am.LoadAssetsFileFromBundle(bun, 0, false);

        var guidesByEv = Guides.ToDictionary(g => g.EvScriptAsset, g => g);
        bool patchedT01 = false, patchedRowan = false, patchedD18 = false;
        int patchedGuides = 0;

        foreach (var info in inst.file.GetAssetsOfType(AssetClassID.MonoBehaviour))
        {
            var bf = am.GetBaseField(inst, info);
            string name = bf["m_Name"].AsString;
            var strList = bf["StrList.Array"];
            var scripts = bf["Scripts.Array"];

            // 1. Twinleaf Town (t01): post-League doorstep arming + Professor Rowan in-person walk-in cutscene
            if (name == "t01")
            {
                int idxArmSub = EnsureString(strList, "ev_t01_newworld_arm");
                int idxArmSkip = EnsureString(strList, "ev_t01_newworld_arm_skip");
                int idxEq = EnsureString(strList, "EQ");
                int idxAnotherOut = EnsureString(strList, "ev_another_out");
                int idxAnotherOutEnd = EnsureString(strList, "ev_another_out_end");
                int idxRowanObj = EnsureString(strList, "T01_NW_DOCTOR");
                int idxAnmIn = EnsureString(strList, "anm_t01_nw_doctor_in");
                int idxAnmOut = EnsureString(strList, "anm_t01_nw_doctor_out");
                int idxSummonMsg = EnsureString(strList, "dp_scenario3%00_msg_newworld_t01_summon");

                // Hook ev_t01_flag_change cleanly (idempotent: remove any prior call to ev_t01_newworld_arm)
                var fc = scripts.Children.First(s => s["Label"].AsString == "ev_t01_flag_change");
                var fcCmds = fc["Commands.Array"];
                fcCmds.Children.RemoveAll(c =>
                    c["Arg.Array"].Children.Count >= 2 &&
                    c["Arg.Array"].Children[0]["data"].AsInt == 28 &&
                    c["Arg.Array"].Children[1]["argType"].AsInt == 5 &&
                    strList.Children[c["Arg.Array"].Children[1]["data"].AsInt].AsString == "ev_t01_newworld_arm");
                fcCmds.Children.Insert(0, MakeCmd(fcCmds, (0, 28), (5, idxArmSub))); // _CALL ev_t01_newworld_arm

                var armSc = CreateOrReplaceScript(scripts, "ev_t01_newworld_arm");
                var aCmds = armSc["Commands.Array"];
                aCmds.Children.Add(MakeCmd(aCmds, (0, 41), (3, FlagRowanNpcHide)));                  // keep T01_NW_DOCTOR hidden on map load
                aCmds.Children.Add(MakeCmd(aCmds, (0, 45), (3, FlagRowanCalled), (5, idxArmSkip)));  // _IF_FLAGON_JUMP 3512 -> skip
                aCmds.Children.Add(MakeCmd(aCmds, (0, 459), (2, ScwkTemp0)));                        // _SYS_FLAG_GAME_CLEAR_GET
                aCmds.Children.Add(MakeCmd(aCmds, (0, 32), (2, ScwkTemp0), (5, idxEq), (1, FloatBits(0f)), (5, idxArmSkip)));
                aCmds.Children.Add(MakeCmd(aCmds, (0, 60), (2, WorkT01Trigger), (1, FloatBits(1f)))); // arm trigger
                aCmds.Children.Add(MakeCmd(aCmds, (0, 29)));                                         // _RET

                var armSkip = CreateOrReplaceScript(scripts, "ev_t01_newworld_arm_skip");
                var asCmds = armSkip["Commands.Array"];
                asCmds.Children.Add(MakeCmd(asCmds, (0, 60), (2, WorkT01Trigger), (1, FloatBits(0f))));
                asCmds.Children.Add(MakeCmd(asCmds, (0, 29)));

                // Rowan walks from (112,880) down 7 to (112,887), spots player (!), walks right 4 to (116,887), faces UP
                var anmIn = CreateOrReplaceScript(scripts, "anm_t01_nw_doctor_in");
                var ai = anmIn["Commands.Array"];
                ai.Children.Add(MakeCmd(ai, (0, 775), (1, FloatBits(4f))));                          // face DOWN
                ai.Children.Add(MakeCmd(ai, (0, 769), (1, FloatBits(7f)), (1, FloatBits(8f))));      // walk DOWN 7
                ai.Children.Add(MakeCmd(ai, (0, 774), (1, FloatBits(4f))));                          // face RIGHT
                ai.Children.Add(MakeCmd(ai, (0, 783)));                                              // ! mark
                ai.Children.Add(MakeCmd(ai, (0, 771), (1, FloatBits(4f)), (1, FloatBits(8f))));      // walk RIGHT 4
                ai.Children.Add(MakeCmd(ai, (0, 773), (1, FloatBits(4f))));                          // face UP toward player
                ai.Children.Add(MakeCmd(ai, (0, 777)));                                              // _ACMD_END

                // Rowan walks left 4 back to (112,887) and north 9 off-screen
                var anmOut = CreateOrReplaceScript(scripts, "anm_t01_nw_doctor_out");
                var ao = anmOut["Commands.Array"];
                ao.Children.Add(MakeCmd(ao, (0, 776), (1, FloatBits(4f))));                          // face LEFT
                ao.Children.Add(MakeCmd(ao, (0, 770), (1, FloatBits(4f)), (1, FloatBits(8f))));      // walk LEFT 4
                ao.Children.Add(MakeCmd(ao, (0, 773), (1, FloatBits(4f))));                          // face UP
                ao.Children.Add(MakeCmd(ao, (0, 768), (1, FloatBits(9f)), (1, FloatBits(8f))));      // walk UP 9
                ao.Children.Add(MakeCmd(ao, (0, 777)));                                              // _ACMD_END

                var posSc = CreateOrReplaceScript(scripts, "pos_t01_newworld_call");
                var pCmds = posSc["Commands.Array"];
                pCmds.Children.Add(MakeCmd(pCmds, (0, 155)));                                        // _EVENT_START
                pCmds.Children.Add(MakeCmd(pCmds, (0, 28), (5, idxAnotherOut)));                     // _CALL ev_another_out
                pCmds.Children.Add(MakeCmd(pCmds, (0, 60), (2, WorkT01Trigger), (1, FloatBits(0f)))); // disarm immediately
                pCmds.Children.Add(MakeCmd(pCmds, (0, 41), (3, FlagRowanCalled)));                   // set 3512 immediately (no loop!)
                pCmds.Children.Add(MakeCmd(pCmds, (0, 43), (3, FlagRowanNpcHide)));                  // _FLAG_RESET 3519
                pCmds.Children.Add(MakeCmd(pCmds, (0, 146), (5, idxRowanObj)));                      // _OBJ_ADD T01_NW_DOCTOR
                pCmds.Children.Add(MakeCmd(pCmds, (0, 136), (5, idxRowanObj), (5, idxAnmIn)));       // _OBJ_ANIME walk-in
                pCmds.Children.Add(MakeCmd(pCmds, (0, 140)));                                        // _OBJ_ANIME_WAIT
                pCmds.Children.Add(MakeCmd(pCmds, (0, 70), (5, idxSummonMsg)));                      // _TALKMSG
                pCmds.Children.Add(MakeCmd(pCmds, (0, 78)));                                         // _LAST_KEYWAIT
                pCmds.Children.Add(MakeCmd(pCmds, (0, 81)));                                         // _TALK_CLOSE
                pCmds.Children.Add(MakeCmd(pCmds, (0, 136), (5, idxRowanObj), (5, idxAnmOut)));      // _OBJ_ANIME walk-out
                pCmds.Children.Add(MakeCmd(pCmds, (0, 140)));                                        // _OBJ_ANIME_WAIT
                pCmds.Children.Add(MakeCmd(pCmds, (0, 147), (5, idxRowanObj)));                      // _OBJ_DEL T01_NW_DOCTOR
                pCmds.Children.Add(MakeCmd(pCmds, (0, 41), (3, FlagRowanNpcHide)));                  // _FLAG_SET 3519
                pCmds.Children.Add(MakeCmd(pCmds, (0, 28), (5, idxAnotherOutEnd)));                  // _CALL ev_another_out_end
                pCmds.Children.Add(MakeCmd(pCmds, (0, 157)));                                        // _EVENT_END
                pCmds.Children.Add(MakeCmd(pCmds, (0, 3)));                                          // _END

                info.SetNewData(bf);
                patchedT01 = true;
            }

            // 2. Sandgem Lab (t02r0101): Professor Rowan personalized per-Legendary briefing
            else if (name == "t02r0101")
            {
                int idxCheck = EnsureString(strList, "ev_rowan_newworld_check");
                int idxCheckEnd = EnsureString(strList, "ev_rowan_newworld_ret");
                int idxBriefStart = EnsureString(strList, "ev_rowan_newworld_brief");
                int idxReviewCheck = EnsureString(strList, "ev_rowan_newworld_review_chk");
                int idxReviewAsk = EnsureString(strList, "ev_rowan_newworld_review_ask");
                int idxNoneYet = EnsureString(strList, "ev_rowan_newworld_none");
                int idxEq = EnsureString(strList, "EQ");
                int idxIntro = EnsureString(strList, "dp_scenario3%00_msg_newworld_rowan_intro");
                int idxOutro = EnsureString(strList, "dp_scenario3%00_msg_newworld_rowan_outro");
                int idxReviewAskMsg = EnsureString(strList, "dp_scenario3%00_msg_newworld_rowan_review_ask");
                int idxNoneMsg = EnsureString(strList, "dp_scenario3%00_msg_newworld_rowan_none_yet");

                // Hook ev_t02r0101_doctor right after _TALK_OBJ_START (cmd 151)
                var docSc = scripts.Children.First(s => s["Label"].AsString == "ev_t02r0101_doctor");
                var docCmds = docSc["Commands.Array"];
                docCmds.Children.RemoveAll(c =>
                    c["Arg.Array"].Children.Count >= 2 &&
                    c["Arg.Array"].Children[0]["data"].AsInt == 28 &&
                    c["Arg.Array"].Children[1]["argType"].AsInt == 5 &&
                    strList.Children[c["Arg.Array"].Children[1]["data"].AsInt].AsString == "ev_rowan_newworld_check");
                int talkStartIdx = docCmds.Children.FindIndex(c =>
                    c["Arg.Array"].Children.Count > 0 && c["Arg.Array"].Children[0]["data"].AsInt == 151);
                if (talkStartIdx < 0)
                    throw new InvalidOperationException("_TALK_OBJ_START not found in ev_t02r0101_doctor");
                docCmds.Children.Insert(talkStartIdx + 1, MakeCmd(docCmds, (0, 28), (5, idxCheck)));

                // ev_rowan_newworld_check: check Game Clear, sync party Legendaries directly into 3500..3505,
                // then check if any caught Legendary is unbriefed
                var chkSc = CreateOrReplaceScript(scripts, "ev_rowan_newworld_check");
                var cCmds = chkSc["Commands.Array"];
                cCmds.Children.Add(MakeCmd(cCmds, (0, 459), (2, ScwkTemp0))); // _SYS_FLAG_GAME_CLEAR_GET
                cCmds.Children.Add(MakeCmd(cCmds, (0, 32), (2, ScwkTemp0), (5, idxEq), (1, FloatBits(0f)), (5, idxCheckEnd)));
                // RomFS-native party sync: if any of the 6 Legendaries is in the active party, set its caught flag immediately
                foreach (var g in Guides)
                {
                    string subPsync = $"ev_rowan_nw_psync_{g.Slug}";
                    int idxPsync = EnsureString(strList, subPsync);
                    cCmds.Children.Add(MakeCmd(cCmds, (0, 28), (5, idxPsync))); // _CALL

                    var psSc = CreateOrReplaceScript(scripts, subPsync);
                    var psCmds = psSc["Commands.Array"];
                    psCmds.Children.Add(MakeCmd(psCmds, (0, 563), (2, ScwkAnswer), (1, FloatBits(g.MonsNo)))); // _TEMOTI_POKE_CHK
                    psCmds.Children.Add(MakeCmd(psCmds, (0, 32), (2, ScwkAnswer), (5, idxEq), (1, FloatBits(0f)), (5, idxCheckEnd)));
                    psCmds.Children.Add(MakeCmd(psCmds, (0, 41), (3, FlagCaughtBase + g.Index))); // _FLAG_SET
                    psCmds.Children.Add(MakeCmd(psCmds, (0, 29))); // _RET
                }
                // Always zero ScwkTemp1 before scanning so stale temp work never triggers a false briefing
                cCmds.Children.Add(MakeCmd(cCmds, (0, 60), (2, ScwkTemp1), (1, FloatBits(0f))));
                // For each of 6 Legendaries: if CAUGHT is ON and BRIEFED is OFF -> jump to brief!
                foreach (var g in Guides)
                {
                    string subUnbriefed = $"ev_rowan_nw_unb_{g.Slug}";
                    int idxSub = EnsureString(strList, subUnbriefed);
                    cCmds.Children.Add(MakeCmd(cCmds, (0, 47), (3, FlagCaughtBase + g.Index), (5, idxSub))); // _IF_FLAGON_CALL
                    cCmds.Children.Add(MakeCmd(cCmds, (0, 32), (2, ScwkTemp1), (5, idxEq), (1, FloatBits(1f)), (5, idxBriefStart)));
                }
                // None unbriefed -> check if any caught at all (for optional review)
                cCmds.Children.Add(MakeCmd(cCmds, (0, 24), (5, idxReviewCheck)));

                foreach (var g in Guides)
                {
                    string subUnbriefed = $"ev_rowan_nw_unb_{g.Slug}";
                    string subDone = $"ev_rowan_nw_unb_{g.Slug}_no";
                    int idxSubDone = EnsureString(strList, subDone);
                    var uSc = CreateOrReplaceScript(scripts, subUnbriefed);
                    var uCmds = uSc["Commands.Array"];
                    uCmds.Children.Add(MakeCmd(uCmds, (0, 60), (2, ScwkTemp1), (1, FloatBits(0f))));
                    uCmds.Children.Add(MakeCmd(uCmds, (0, 45), (3, FlagBriefedBase + g.Index), (5, idxSubDone))); // already briefed
                    uCmds.Children.Add(MakeCmd(uCmds, (0, 60), (2, ScwkTemp1), (1, FloatBits(1f)))); // unbriefed!
                    uCmds.Children.Add(MakeCmd(uCmds, (0, 29)));

                    var dSc = CreateOrReplaceScript(scripts, subDone);
                    dSc["Commands.Array"].Children.Add(MakeCmd(dSc["Commands.Array"], (0, 29)));
                }

                // Review check: if any of 3500..3505 is ON -> ask Yes/No to review; else -> none_yet
                var revChk = CreateOrReplaceScript(scripts, "ev_rowan_newworld_review_chk");
                var rcCmds = revChk["Commands.Array"];
                foreach (var g in Guides)
                    rcCmds.Children.Add(MakeCmd(rcCmds, (0, 45), (3, FlagCaughtBase + g.Index), (5, idxReviewAsk)));
                rcCmds.Children.Add(MakeCmd(rcCmds, (0, 24), (5, idxNoneYet)));

                var revAsk = CreateOrReplaceScript(scripts, "ev_rowan_newworld_review_ask");
                var raCmds = revAsk["Commands.Array"];
                raCmds.Children.Add(MakeCmd(raCmds, (0, 70), (5, idxReviewAskMsg)));
                raCmds.Children.Add(MakeCmd(raCmds, (0, 96), (2, ScwkAnswer))); // _YES_NO_WIN (0=Yes, 1=No)
                raCmds.Children.Add(MakeCmd(raCmds, (0, 32), (2, ScwkAnswer), (5, idxEq), (1, FloatBits(0f)), (5, idxBriefStart)));
                raCmds.Children.Add(MakeCmd(raCmds, (0, 81))); // _TALK_CLOSE cleanly before returning
                raCmds.Children.Add(MakeCmd(raCmds, (0, 29)));

                // Post-League player who hasn't caught any of the 6 yet: 1-time hint using dedicated flag 3520
                // (separate from FlagRowanCalled=3512 so Twinleaf's walk-in cutscene never silences Rowan's lab hint)
                var noneSc = CreateOrReplaceScript(scripts, "ev_rowan_newworld_none");
                var nCmds = noneSc["Commands.Array"];
                nCmds.Children.Add(MakeCmd(nCmds, (0, 45), (3, FlagRowanNoneHint), (5, idxCheckEnd)));
                nCmds.Children.Add(MakeCmd(nCmds, (0, 41), (3, FlagRowanNoneHint)));
                nCmds.Children.Add(MakeCmd(nCmds, (0, 41), (3, FlagRowanCalled)));
                nCmds.Children.Add(MakeCmd(nCmds, (0, 60), (2, WorkT01Trigger), (1, FloatBits(0f))));
                nCmds.Children.Add(MakeCmd(nCmds, (0, 70), (5, idxNoneMsg)));
                nCmds.Children.Add(MakeCmd(nCmds, (0, 78)));
                nCmds.Children.Add(MakeCmd(nCmds, (0, 81))); // _TALK_CLOSE cleanly before returning
                nCmds.Children.Add(MakeCmd(nCmds, (0, 29)));

                // Personalized briefing: ONLY speaks lines for Legendaries whose FLAG_CAUGHT_* is ON!
                var brSc = CreateOrReplaceScript(scripts, "ev_rowan_newworld_brief");
                var bCmds = brSc["Commands.Array"];
                bCmds.Children.Add(MakeCmd(bCmds, (0, 41), (3, FlagRowanCalled))); // mark Twinleaf trigger seen
                bCmds.Children.Add(MakeCmd(bCmds, (0, 60), (2, WorkT01Trigger), (1, FloatBits(0f))));
                bCmds.Children.Add(MakeCmd(bCmds, (0, 70), (5, idxIntro)));
                bCmds.Children.Add(MakeCmd(bCmds, (0, 78)));
                foreach (var g in Guides)
                {
                    string spLbl = $"ev_rowan_nw_say_{g.Slug}";
                    int idxSp = EnsureString(strList, spLbl);
                    bCmds.Children.Add(MakeCmd(bCmds, (0, 47), (3, FlagCaughtBase + g.Index), (5, idxSp))); // _IF_FLAGON_CALL

                    int idxSpMsg = EnsureString(strList, $"dp_scenario3%00_msg_newworld_rowan_{g.Slug}");
                    var spSc = CreateOrReplaceScript(scripts, spLbl);
                    var spCmds = spSc["Commands.Array"];
                    spCmds.Children.Add(MakeCmd(spCmds, (0, 70), (5, idxSpMsg)));
                    spCmds.Children.Add(MakeCmd(spCmds, (0, 78)));
                    spCmds.Children.Add(MakeCmd(spCmds, (0, 41), (3, FlagBriefedBase + g.Index))); // mark species briefed
                    spCmds.Children.Add(MakeCmd(spCmds, (0, 29)));
                }
                bCmds.Children.Add(MakeCmd(bCmds, (0, 70), (5, idxOutro)));
                bCmds.Children.Add(MakeCmd(bCmds, (0, 78)));
                bCmds.Children.Add(MakeCmd(bCmds, (0, 81)));
                bCmds.Children.Add(MakeCmd(bCmds, (0, 153)));
                bCmds.Children.Add(MakeCmd(bCmds, (0, 3))); // end cleanly after briefing

                var retSc = CreateOrReplaceScript(scripts, "ev_rowan_newworld_ret");
                retSc["Commands.Array"].Children.Add(MakeCmd(retSc["Commands.Array"], (0, 29)));

                info.SetNewData(bf);
                patchedRowan = true;
            }

            // 3. Six Sinnoh Departure Guide NPCs + Phase 3 Animated Movement Transition
            else if (guidesByEv.TryGetValue(name, out var g))
            {
                string baseLbl = $"ev_nw_guide_{g.Slug}";
                string preLbl = $"{baseLbl}_pre";
                string needLbl = $"{baseLbl}_need";
                string promptLbl = $"{baseLbl}_prompt";
                string cancelLbl = $"{baseLbl}_cancel";

                int idxEq = EnsureString(strList, "EQ");
                int idxPre = EnsureString(strList, preLbl);
                int idxNeed = EnsureString(strList, needLbl);
                int idxPrompt = EnsureString(strList, promptLbl);
                int idxCancel = EnsureString(strList, cancelLbl);
                int idxPreMsg = EnsureString(strList, "dp_scenario3%00_msg_newworld_guide_preleague");
                int idxNeedMsg = EnsureString(strList, $"dp_scenario3%00_msg_newworld_need_{g.Slug}");
                int idxTeachMsg = EnsureString(strList, $"dp_scenario3%00_msg_newworld_teach_{g.Slug}");
                int idxPromptMsg = EnsureString(strList, $"dp_scenario3%00_msg_newworld_prompt_{g.Slug}");
                int idxCancelMsg = EnsureString(strList, "dp_scenario3%00_msg_newworld_guide_cancel");
                int idxSe = EnsureString(strList, "S_FI012");
                int idxWipeDiv = EnsureString(strList, "SCR_WIPE_DIV");
                int idxD18Zone = EnsureString(strList, "D18");
                int idxHero = EnsureString(strList, "HERO");

                var mainSc = CreateOrReplaceScript(scripts, baseLbl);
                var m = mainSc["Commands.Array"];
                m.Children.Add(MakeCmd(m, (0, 151))); // _TALK_OBJ_START
                // Check Game Clear
                m.Children.Add(MakeCmd(m, (0, 459), (2, ScwkTemp0)));
                m.Children.Add(MakeCmd(m, (0, 32), (2, ScwkTemp0), (5, idxEq), (1, FloatBits(0f)), (5, idxPre)));
                // Check exact Legendary in active party (non-Egg) via _TEMOTI_POKE_CHK (563)
                m.Children.Add(MakeCmd(m, (0, 563), (2, ScwkAnswer), (1, FloatBits(g.MonsNo))));
                m.Children.Add(MakeCmd(m, (0, 32), (2, ScwkAnswer), (5, idxEq), (1, FloatBits(0f)), (5, idxNeed)));
                // First-time travel teaching sequence
                m.Children.Add(MakeCmd(m, (0, 45), (3, FlagLearnedBase + g.Index), (5, idxPrompt)));
                m.Children.Add(MakeCmd(m, (0, 70), (5, idxTeachMsg)));
                m.Children.Add(MakeCmd(m, (0, 78)));
                m.Children.Add(MakeCmd(m, (0, 41), (3, FlagLearnedBase + g.Index)));
                m.Children.Add(MakeCmd(m, (0, 24), (5, idxPrompt)));

                // Travel confirmation + Phase 3 3-Beat Animated Movement Sequence!
                var prSc = CreateOrReplaceScript(scripts, promptLbl);
                var pr = prSc["Commands.Array"];
                pr.Children.Add(MakeCmd(pr, (0, 70), (5, idxPromptMsg)));
                pr.Children.Add(MakeCmd(pr, (0, 96), (2, ScwkAnswer))); // _YES_NO_WIN
                pr.Children.Add(MakeCmd(pr, (0, 32), (2, ScwkAnswer), (5, idxEq), (1, FloatBits(1f)), (5, idxCancel)));
                pr.Children.Add(MakeCmd(pr, (0, 81))); // _TALK_CLOSE

                // === BEAT 1: Departure (Legendary Cry + Energy Surge + Camera Shake) ===
                pr.Children.Add(MakeCmd(pr, (0, 112), (1, FloatBits(g.MonsNo)), (1, FloatBits(0f)), (1, FloatBits(0f)))); // _VOICE_PLAY
                pr.Children.Add(MakeCmd(pr, (0, 113))); // _VOICE_WAIT
                pr.Children.Add(MakeCmd(pr, (0, 109), (5, idxSe))); // _SE_PLAY
                pr.Children.Add(MakeCmd(pr, (0, 972), (1, FloatBits(12f)), (1, FloatBits(1f)), (1, FloatBits(0f)), (1, FloatBits(15f)), (1, FloatBits(180f)))); // _CAMERA_SHAKE
                pr.Children.Add(MakeCmd(pr, (0, 4), (1, FloatBits(18f)), (2, ScwkTemp0))); // _TIME_WAIT 18 frames

                // === BEAT 2: Transit (Radiant Motion White-Out + Flight Beat) ===
                pr.Children.Add(MakeCmd(pr, (0, 281), (5, idxWipeDiv), (1, FloatBits(6f)))); // _WHITE_OUT
                pr.Children.Add(MakeCmd(pr, (0, 784))); // _FADE_WAIT
                pr.Children.Add(MakeCmd(pr, (0, 4), (1, FloatBits(18f)), (2, ScwkTemp0))); // _TIME_WAIT 18 frames

                // === BEAT 3: Arrival at Species-Specific New World Entry Point + Radiant Fade-In ===
                // BDSP 1.3.0 _MAP_CHANGE_NONE_FADE (286) requires 2 args: (string zoneCode, float locatorIndex)
                pr.Children.Add(MakeCmd(pr, (0, 286), (5, idxD18Zone), (1, FloatBits(0f)))); // _MAP_CHANGE_NONE_FADE ("D18", 0)
                // Position player at species-specific Flower Paradise rim while screen is white (y=5f matches vanilla ev_d18_legend_01)
                pr.Children.Add(MakeCmd(pr, (0, 1062), (5, idxHero), (1, FloatBits(-g.LandX)), (1, FloatBits(5f)), (1, FloatBits(g.LandY)))); // _OBJ_POS_CHANGE_WORLD
                float landYaw = g.LandDir switch { 0 => 0f, 1 => 180f, 2 => 270f, _ => 90f };
                pr.Children.Add(MakeCmd(pr, (0, 506), (5, idxHero), (1, FloatBits(landYaw)))); // _SXY_DIR_CHANGE
                pr.Children.Add(MakeCmd(pr, (0, 282), (5, idxWipeDiv), (1, FloatBits(6f)))); // _WHITE_IN
                pr.Children.Add(MakeCmd(pr, (0, 784))); // _FADE_WAIT
                pr.Children.Add(MakeCmd(pr, (0, 109), (5, idxSe))); // arrival chime
                pr.Children.Add(MakeCmd(pr, (0, 153))); // _TALK_OBJ_END (restores player controls cleanly!)
                pr.Children.Add(MakeCmd(pr, (0, 3)));   // _END

                void MakeSimpleClose(string lbl, int msgIdx)
                {
                    var s = CreateOrReplaceScript(scripts, lbl);
                    var sc = s["Commands.Array"];
                    sc.Children.Add(MakeCmd(sc, (0, 70), (5, msgIdx)));
                    sc.Children.Add(MakeCmd(sc, (0, 78)));
                    sc.Children.Add(MakeCmd(sc, (0, 81)));
                    sc.Children.Add(MakeCmd(sc, (0, 153)));
                    sc.Children.Add(MakeCmd(sc, (0, 3)));
                }
                MakeSimpleClose(preLbl, idxPreMsg);
                MakeSimpleClose(needLbl, idxNeedMsg);
                MakeSimpleClose(cancelLbl, idxCancelMsg);

                info.SetNewData(bf);
                patchedGuides++;
            }

            // 4. New World Map MVP (d18): Nurse Joy, Return Guide (reverse animation), Explorer NPCs, 6 Wild Pokémon
            else if (name == "d18")
            {
                int idxEq = EnsureString(strList, "EQ");
                int idxWipeDiv = EnsureString(strList, "SCR_WIPE_DIV");
                int idxHealMe = EnsureString(strList, "M_FI002");
                int idxSe = EnsureString(strList, "S_FI012");
                int idxT02Zone = EnsureString(strList, "T02");

                int idxNurse1 = EnsureString(strList, "dp_scenario3%00_msg_newworld_nurse_welcome");
                int idxNurse2 = EnsureString(strList, "dp_scenario3%00_msg_newworld_nurse_done");
                int idxRetAsk = EnsureString(strList, "dp_scenario3%00_msg_newworld_return_ask");
                int idxRetCancel = EnsureString(strList, "dp_scenario3%00_msg_newworld_return_cancel");
                int idxRetCancelLbl = EnsureString(strList, "ev_d18_nw_return_cancel");
                int idxResearcher = EnsureString(strList, "dp_scenario3%00_msg_newworld_researcher");
                int idxExplorer = EnsureString(strList, "dp_scenario3%00_msg_newworld_explorer");

                // Nurse Joy (smooth outdoor Pokémon Center heal via _PC_KAIFUKU)
                var nurse = CreateOrReplaceScript(scripts, "ev_d18_nw_nurse");
                var nc = nurse["Commands.Array"];
                nc.Children.Add(MakeCmd(nc, (0, 151))); // _TALK_OBJ_START
                nc.Children.Add(MakeCmd(nc, (0, 70), (5, idxNurse1)));
                nc.Children.Add(MakeCmd(nc, (0, 78)));
                nc.Children.Add(MakeCmd(nc, (0, 81)));
                nc.Children.Add(MakeCmd(nc, (0, 283), (5, idxWipeDiv), (1, FloatBits(3f)))); // _BLACK_OUT
                nc.Children.Add(MakeCmd(nc, (0, 784))); // _FADE_WAIT
                nc.Children.Add(MakeCmd(nc, (0, 480))); // _PC_KAIFUKU (full party heal)
                nc.Children.Add(MakeCmd(nc, (0, 115), (5, idxHealMe))); // _ME_PLAY M_FI002
                nc.Children.Add(MakeCmd(nc, (0, 116))); // _ME_WAIT
                nc.Children.Add(MakeCmd(nc, (0, 284), (5, idxWipeDiv), (1, FloatBits(3f)))); // _BLACK_IN
                nc.Children.Add(MakeCmd(nc, (0, 784))); // _FADE_WAIT
                nc.Children.Add(MakeCmd(nc, (0, 70), (5, idxNurse2)));
                nc.Children.Add(MakeCmd(nc, (0, 78)));
                nc.Children.Add(MakeCmd(nc, (0, 81)));
                nc.Children.Add(MakeCmd(nc, (0, 153))); // _TALK_OBJ_END
                nc.Children.Add(MakeCmd(nc, (0, 3)));   // _END

                // Return Guide (reverse 3-beat animated travel back to Sandgem Town!)
                var ret = CreateOrReplaceScript(scripts, "ev_d18_nw_return");
                var rc = ret["Commands.Array"];
                rc.Children.Add(MakeCmd(rc, (0, 151)));
                rc.Children.Add(MakeCmd(rc, (0, 70), (5, idxRetAsk)));
                rc.Children.Add(MakeCmd(rc, (0, 96), (2, ScwkAnswer)));
                rc.Children.Add(MakeCmd(rc, (0, 32), (2, ScwkAnswer), (5, idxEq), (1, FloatBits(1f)), (5, idxRetCancelLbl)));
                rc.Children.Add(MakeCmd(rc, (0, 81)));
                rc.Children.Add(MakeCmd(rc, (0, 109), (5, idxSe)));
                rc.Children.Add(MakeCmd(rc, (0, 972), (1, FloatBits(12f)), (1, FloatBits(1f)), (1, FloatBits(0f)), (1, FloatBits(15f)), (1, FloatBits(180f))));
                rc.Children.Add(MakeCmd(rc, (0, 4), (1, FloatBits(15f)), (2, ScwkTemp0)));
                rc.Children.Add(MakeCmd(rc, (0, 281), (5, idxWipeDiv), (1, FloatBits(6f)))); // _WHITE_OUT
                rc.Children.Add(MakeCmd(rc, (0, 784)));
                rc.Children.Add(MakeCmd(rc, (0, 4), (1, FloatBits(15f)), (2, ScwkTemp0)));
                // Verified vanilla Sandgem Town warp locator 2 (directly outside Professor Rowan's Lab)
                rc.Children.Add(MakeCmd(rc, (0, 286), (5, idxT02Zone), (1, FloatBits(2f)))); // _MAP_CHANGE_NONE_FADE ("T02", 2)
                rc.Children.Add(MakeCmd(rc, (0, 282), (5, idxWipeDiv), (1, FloatBits(6f)))); // _WHITE_IN
                rc.Children.Add(MakeCmd(rc, (0, 784)));
                rc.Children.Add(MakeCmd(rc, (0, 153)));
                rc.Children.Add(MakeCmd(rc, (0, 3)));

                var retCan = CreateOrReplaceScript(scripts, "ev_d18_nw_return_cancel");
                var rcc = retCan["Commands.Array"];
                rcc.Children.Add(MakeCmd(rcc, (0, 70), (5, idxRetCancel)));
                rcc.Children.Add(MakeCmd(rcc, (0, 78)));
                rcc.Children.Add(MakeCmd(rcc, (0, 81)));
                rcc.Children.Add(MakeCmd(rcc, (0, 153)));
                rcc.Children.Add(MakeCmd(rcc, (0, 3)));

                // Researcher & Explorer NPCs
                void MakeTalkNpc(string lbl, int msgIdx)
                {
                    var s = CreateOrReplaceScript(scripts, lbl);
                    var sc = s["Commands.Array"];
                    sc.Children.Add(MakeCmd(sc, (0, 151)));
                    sc.Children.Add(MakeCmd(sc, (0, 70), (5, msgIdx)));
                    sc.Children.Add(MakeCmd(sc, (0, 78)));
                    sc.Children.Add(MakeCmd(sc, (0, 81)));
                    sc.Children.Add(MakeCmd(sc, (0, 153)));
                    sc.Children.Add(MakeCmd(sc, (0, 3)));
                }
                MakeTalkNpc("ev_d18_nw_researcher", idxResearcher);
                MakeTalkNpc("ev_d18_nw_explorer", idxExplorer);

                // Clean _END target if the player blacks out during a D18 wild battle (avoids _TALK_OBJ_END on unloaded map)
                int idxWildLoseEnd = EnsureString(strList, "ev_d18_nw_wild_lose_end");
                var loseEnd = CreateOrReplaceScript(scripts, "ev_d18_nw_wild_lose_end");
                loseEnd["Commands.Array"].Children.Add(MakeCmd(loseEnd["Commands.Array"], (0, 3))); // _END

                // 6 Repeatable Wild Overworld Pokémon Encounters
                foreach (var w in NewWorldWildPokemon)
                {
                    int idxWildMsg = EnsureString(strList, $"dp_scenario3%00_msg_newworld_wild_{w.Slug}");
                    var ws = CreateOrReplaceScript(scripts, $"ev_d18_nw_wild_{w.Slug}");
                    var wc = ws["Commands.Array"];
                    wc.Children.Add(MakeCmd(wc, (0, 151))); // _TALK_OBJ_START
                    wc.Children.Add(MakeCmd(wc, (0, 112), (1, FloatBits(w.MonsNo)), (1, FloatBits(0f)), (1, FloatBits(0f)))); // _VOICE_PLAY
                    wc.Children.Add(MakeCmd(wc, (0, 70), (5, idxWildMsg)));
                    wc.Children.Add(MakeCmd(wc, (0, 113))); // _VOICE_WAIT
                    wc.Children.Add(MakeCmd(wc, (0, 78)));
                    wc.Children.Add(MakeCmd(wc, (0, 81)));
                    wc.Children.Add(MakeCmd(wc, (0, 401), (1, FloatBits(w.MonsNo)), (1, FloatBits(w.Level)))); // _WILD_BTL_SET
                    wc.Children.Add(MakeCmd(wc, (0, 346), (2, ScwkAnswer), (1, FloatBits(w.MonsNo)))); // _SEACRET_POKE_RETRY_CHECK
                    wc.Children.Add(MakeCmd(wc, (0, 32), (2, ScwkAnswer), (5, idxEq), (1, FloatBits(0f)), (5, idxWildLoseEnd))); // blackout -> _END
                    wc.Children.Add(MakeCmd(wc, (0, 153))); // _TALK_OBJ_END
                    wc.Children.Add(MakeCmd(wc, (0, 3)));   // _END
                }

                info.SetNewData(bf);
                patchedD18 = true;
            }
        }

        if (!patchedT01 || !patchedRowan || patchedGuides != Guides.Length || !patchedD18)
            throw new InvalidOperationException(
                $"ev_script patch incomplete: t01={patchedT01}, rowan={patchedRowan}, guides={patchedGuides}/{Guides.Length}, d18={patchedD18}");

        SaveBundleLz4(am, bun, inst.file, evPath);
        Console.WriteLine($"Patched ev_script: t01 + t02r0101 (Rowan) + {patchedGuides} Guides + d18 (New World MVP).");
    }

    private static void MirrorDeltaToRomfs()
    {
        string[] relPaths =
        {
            "Dpr/masterdatas",
            "Dpr/ev_script",
            "Message/english",
        };
        foreach (var rel in relPaths)
        {
            string src = Path.Combine(DeltaAssetDir, rel);
            string dst = Path.Combine(RomfsAssetDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.Copy(src, dst, overwrite: true);
        }
        Console.WriteLine("Mirrored modified masterdatas, ev_script, and Message/english to romfs/ (byte-identical).");
    }

    public static int Main()
    {
        var msgs = BuildAllMessages();
        PatchMessageEnglish(msgs);
        PatchMasterdatas();
        PatchEvScript();
        MirrorDeltaToRomfs();
        Console.WriteLine("[PASS] PatchNewWorld completed Phases 2, 3, and 4 cleanly!");
        return 0;
    }
}
