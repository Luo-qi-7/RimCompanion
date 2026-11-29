using System;
using System.Collections.Generic;

namespace RimCompanion
{
    public static class CompanionToolCatalog
    {
        public class ToolDef
        {
            public string name;
            public string category;
            public string permission;
        }

        public static readonly ToolDef[] All = new ToolDef[]
        {
            new ToolDef { name = "dlc_features", category = "dlc", permission = "DLC.query" },
            new ToolDef { name = "mech_control", category = "dlc", permission = "DLC.mech" },
            new ToolDef { name = "mech_repair", category = "dlc", permission = "DLC.mech" },
            new ToolDef { name = "mech_haul", category = "dlc", permission = "DLC.mech" },
            new ToolDef { name = "mech_disconnect", category = "dlc", permission = "DLC.mech_destructive" },
            new ToolDef { name = "mech_disassemble", category = "dlc", permission = "DLC.mech_destructive" },
            new ToolDef { name = "mech_autorepair", category = "dlc", permission = "DLC.mech" },
            new ToolDef { name = "mech_carrier_release", category = "dlc", permission = "DLC.mech" },
            new ToolDef { name = "mech_escort", category = "dlc", permission = "DLC.mech" },
            new ToolDef { name = "mech_bill", category = "dlc", permission = "DLC.mech" },
            new ToolDef { name = "pollution_area", category = "dlc", permission = "DLC.pollution" },
            new ToolDef { name = "scanner_init", category = "dlc", permission = "DLC.device" },
            new ToolDef { name = "scanner_cancel", category = "dlc", permission = "DLC.device" },
            new ToolDef { name = "dlc_enter_device", category = "dlc", permission = "DLC.device" },
            new ToolDef { name = "mech_ripscan", category = "dlc", permission = "DLC.ripscan" },
            new ToolDef { name = "psyfocus_target", category = "dlc", permission = "DLC.care" },
            new ToolDef { name = "hemogen_target", category = "dlc", permission = "DLC.care" },
            new ToolDef { name = "deathrest_auto", category = "dlc", permission = "DLC.care" },
            new ToolDef { name = "dlc_assign", category = "dlc", permission = "DLC.care" },
            new ToolDef { name = "ideology_role", category = "dlc", permission = "DLC.role" },
            new ToolDef { name = "dlc_ability_cell", category = "dlc", permission = "DLC.ability" },
            new ToolDef { name = "dlc_ability_pair", category = "dlc", permission = "DLC.ability" },
            new ToolDef { name = "ghoul_infuse", category = "dlc", permission = "DLC.medical" },
            new ToolDef { name = "ghoul_move", category = "dlc", permission = "DLC.ghoul" },
            new ToolDef { name = "ghoul_attack", category = "dlc", permission = "DLC.ghoul" },
            new ToolDef { name = "ghoul_feed", category = "dlc", permission = "DLC.ghoul" },
            new ToolDef { name = "ghoul_rest", category = "dlc", permission = "DLC.ghoul" },
            new ToolDef { name = "ghoul_undraft", category = "dlc", permission = "DLC.ghoul" },
            new ToolDef { name = "dlc_prioritize", category = "dlc", permission = "DLC.maintenance" },
            new ToolDef { name = "dlc_status", category = "dlc", permission = "DLC.query" },
            new ToolDef { name = "dlc_inspect", category = "dlc", permission = "DLC.query" },
            new ToolDef { name = "mech_mode", category = "dlc", permission = "DLC.mech" },
            new ToolDef { name = "mech_group", category = "dlc", permission = "DLC.mech" },
            new ToolDef { name = "mech_charge", category = "dlc", permission = "DLC.mech" },
            new ToolDef { name = "mech_move", category = "dlc", permission = "DLC.mech" },
            new ToolDef { name = "mech_attack", category = "dlc", permission = "DLC.mech" },
            new ToolDef { name = "mech_undraft", category = "dlc", permission = "DLC.mech" },
            new ToolDef { name = "entity_contain", category = "dlc", permission = "DLC.contain" },
            new ToolDef { name = "entity_study", category = "dlc", permission = "DLC.study" },
            new ToolDef { name = "fishing_zone", category = "dlc", permission = "DLC.fishing" },
            new ToolDef { name = "fishing_config", category = "dlc", permission = "DLC.fishing" },
            new ToolDef { name = "refuel_config", category = "dlc", permission = "DLC.refuel" },
            new ToolDef { name = "dlc_options", category = "dlc", permission = "DLC.query" },
            new ToolDef { name = "dlc_interact", category = "dlc", permission = "DLC.interact" },
            new ToolDef { name = "mech_boss_options", category = "dlc", permission = "DLC.query" },
            new ToolDef { name = "mech_boss_call", category = "dlc", permission = "DLC.boss" },
            new ToolDef { name = "dlc_ability", category = "dlc", permission = "DLC.ability" },
            new ToolDef { name = "work_priorities", category = "pawns", permission = "C.work" },
            new ToolDef { name = "plan", category = "control", permission = "none" },
            new ToolDef { name = "no_action", category = "control", permission = "none" },
            new ToolDef { name = "say", category = "communication", permission = "none" },
            new ToolDef { name = "request_player", category = "communication", permission = "none" },
            new ToolDef { name = "note_add", category = "memory", permission = "none" },
            new ToolDef { name = "note_read", category = "memory", permission = "none" },
            new ToolDef { name = "colonist_status", category = "inspection", permission = "COLONIST_STATUS" },
            new ToolDef { name = "quest_list", category = "inspection", permission = "QUEST_LIST" },
            new ToolDef { name = "quest_detail", category = "inspection", permission = "QUEST_DETAIL" },
            new ToolDef { name = "note_done", category = "memory", permission = "none" },
            new ToolDef { name = "map_scan", category = "inspection", permission = "MAP_SCAN" },
            new ToolDef { name = "guide_done", category = "progress", permission = "none" },
            new ToolDef { name = "preset_build", category = "building", permission = "PRESET" },
            new ToolDef { name = "preset_done", category = "progress", permission = "PRESET_DONE" },
            new ToolDef { name = "preset_retry", category = "building", permission = "PRESET_RETRY" },
            new ToolDef { name = "move_all", category = "pawn", permission = "M" },
            new ToolDef { name = "draft", category = "combat", permission = "D" },
            new ToolDef { name = "attack_all", category = "combat", permission = "A" },
            new ToolDef { name = "build_room", category = "building", permission = "Q" },
            new ToolDef { name = "build", category = "building", permission = "B" },
            new ToolDef { name = "build_perimeter", category = "building", permission = "F" },
            new ToolDef { name = "grow_fertile", category = "zone", permission = "G" },
            new ToolDef { name = "grow_rectangle", category = "zone", permission = "G" },
            new ToolDef { name = "stockpile", category = "zone", permission = "S" },
            new ToolDef { name = "dump_stockpile", category = "zone", permission = "S" },
            new ToolDef { name = "production_add", category = "production", permission = "P" },
            new ToolDef { name = "research", category = "research", permission = "R" },
            new ToolDef { name = "designate_area", category = "designation", permission = "T.<action>" },
            new ToolDef { name = "mine_ore_vein", category = "designation", permission = "ORE" },
            new ToolDef { name = "designate_target", category = "designation", permission = "X.<action>" },
            new ToolDef { name = "direct_job", category = "pawn", permission = "J.<action>" },
            new ToolDef { name = "timetable_all", category = "pawn_settings", permission = "C.timetable" },
            new ToolDef { name = "medical_care", category = "pawn_settings", permission = "C.medical" },
            new ToolDef { name = "assign_policy", category = "pawn_settings", permission = "C.policy" },
            new ToolDef { name = "gear", category = "pawn", permission = "C.gear" },
            new ToolDef { name = "roof", category = "zone", permission = "C.roof" },
            new ToolDef { name = "home_area", category = "zone", permission = "C.home" },
            new ToolDef { name = "storage_priority", category = "storage", permission = "C.storepriority" },
            new ToolDef { name = "storage_allow", category = "storage", permission = "C.storeallow" },
            new ToolDef { name = "storage_clear", category = "storage", permission = "C.storeclear" },
            new ToolDef { name = "storage_delete_dump", category = "storage", permission = "C.storedelete" },
            new ToolDef { name = "prisoner_recruit", category = "prisoner", permission = "C.prisoner" },
            new ToolDef { name = "prisoner_release", category = "prisoner", permission = "C.prisoner" },
            new ToolDef { name = "prisoner_interaction", category = "prisoner", permission = "C.prisoner" },
            new ToolDef { name = "bed_mode", category = "building_settings", permission = "C.bed" },
            new ToolDef { name = "door_mode", category = "building_settings", permission = "C.door" },
            new ToolDef { name = "deep_resource", category = "resource", permission = "C.deep" },
            new ToolDef { name = "timetable_hours", category = "pawn_settings", permission = "C.timetablehour" },
            new ToolDef { name = "self_tend", category = "pawn_settings", permission = "C.selftend" },
            new ToolDef { name = "hostility_response", category = "pawn_settings", permission = "C.hostility" },
            new ToolDef { name = "allowed_area_assign", category = "zone", permission = "C.area" },
            new ToolDef { name = "allowed_area_create", category = "zone", permission = "C.area_new" },
            new ToolDef { name = "policy_create", category = "policy", permission = "C.policycreate" },
            new ToolDef { name = "policy_edit", category = "policy", permission = "C.policyedit" },
            new ToolDef { name = "storage_category", category = "storage", permission = "C.storecategory" },
            new ToolDef { name = "storage_dedicated", category = "storage", permission = "C.storededicated" },
            new ToolDef { name = "temperature", category = "building_settings", permission = "C.temp" },
            new ToolDef { name = "auto_rebuild", category = "building_settings", permission = "C.rebuild" },
            new ToolDef { name = "home_area_auto", category = "zone", permission = "C.homeauto" },
            new ToolDef { name = "floor", category = "building", permission = "C.floor" },
            new ToolDef { name = "power_conduit", category = "building", permission = "C.conduit" },
            new ToolDef { name = "hidden_conduit", category = "building", permission = "C.hiddenconduit" },
            new ToolDef { name = "defense", category = "combat", permission = "C.defense" },
            new ToolDef { name = "surgery", category = "medical", permission = "C.surgery" },
            new ToolDef { name = "animal_train", category = "animal", permission = "C.animal" },
            new ToolDef { name = "animal_release", category = "animal", permission = "C.animal" },
            new ToolDef { name = "animal_flag", category = "animal", permission = "C.animal" },
            new ToolDef { name = "deep_drill_auto", category = "resource", permission = "C.deepauto" },
            new ToolDef { name = "bill_config", category = "production", permission = "C.bill" },
            new ToolDef { name = "bill_order", category = "production", permission = "C.billorder" },
            new ToolDef { name = "ritual", category = "ideology", permission = "C.ritual" },
            new ToolDef { name = "culture_chairs", category = "ideology", permission = "C.culturechair" },
            new ToolDef { name = "world_caravan", category = "world", permission = "WORLD.caravan" },
            new ToolDef { name = "world_move", category = "world", permission = "WORLD.move" },
            new ToolDef { name = "world_load", category = "world", permission = "WORLD.load" },
            new ToolDef { name = "world_launch", category = "world", permission = "WORLD.launch" },
            new ToolDef { name = "world_trade_ui", category = "world", permission = "WORLD.trade" },
            new ToolDef { name = "world_trade", category = "world", permission = "WORLD.trade" },
        };

        public static ToolDef Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (ToolDef t in All) if (string.Equals(t.name, name, StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }

        public static List<string> Names()
        {
            List<string> list = new List<string>();
            foreach (ToolDef t in All) list.Add(t.name + "(" + t.category + ")");
            return list;
        }
    }
}