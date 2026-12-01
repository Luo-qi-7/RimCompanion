using System;
using System.Collections.Generic;
using System.Text;
using Verse;

namespace RimCompanion
{
    public static class CompanionToolCatalog
    {
        public class ToolDef
        {
            public string name;
            public string category;
            public string permission;
            public string description;   // 给模型看的一句话描述
            public bool implemented;     // 是否已在某个 Execute*Tool / 主 switch 里实现
        }

        public static readonly ToolDef[] All = new ToolDef[]
        {
            new ToolDef { name = "move_to", category = "control", permission = "none", description = "命令伙伴移动到地图坐标 x,z", implemented = true },
            new ToolDef { name = "follow_player", category = "control", permission = "none", description = "命令伙伴跟随主角（跟到主角附近，持续一段时间）", implemented = true },
            new ToolDef { name = "chop_nearest_tree", category = "control", permission = "none", description = "标记并砍伐最近的树", implemented = true },
            new ToolDef { name = "harvest_nearest_berry", category = "control", permission = "none", description = "标记并采集最近的浆果/可采集植物", implemented = true },
            new ToolDef { name = "haul_nearest", category = "control", permission = "none", description = "把附近可搬运的物品搬到最近储存区", implemented = true },
            new ToolDef { name = "treat_player", category = "control", permission = "none", description = "为受伤的主角/患者提供治疗（自动找药）", implemented = true },
            new ToolDef { name = "rescue_player", category = "control", permission = "none", description = "救援倒下的主角（跨图先把主角拉到身边再救）", implemented = true },
            new ToolDef { name = "set_need", category = "control", permission = "none", description = "调整伙伴某项需求（need=mood|food|rest|joy，amount 为 0-100）", implemented = true },
            new ToolDef { name = "add_mood", category = "control", permission = "none", description = "为伙伴添加一条心情记忆（amount -99..99，durationDays 天数，text 为心情名）", implemented = true },
            new ToolDef { name = "add_affection", category = "control", permission = "none", description = "调整伙伴对主角的好感度（amount -5..5）", implemented = true },
            new ToolDef { name = "undo_blueprints", category = "control", permission = "none", description = "撤销最近一次规划放置的蓝图", implemented = true },
            new ToolDef { name = "plan_starter_base", category = "control", permission = "none", description = "规划一个开局基地布局（stuff 为可选建材）", implemented = true },
            new ToolDef { name = "plan_preset_room", category = "building", permission = "none", description = "按房间预设规划放置房间蓝图（preset 为预设名，stuff 可选建材）", implemented = true },
            new ToolDef { name = "dlc_features", category = "dlc", permission = "DLC.query", description = "查询当前启用的 DLC（皇权/文化/生物科技/异象/奥德赛）概况", implemented = true },
            new ToolDef { name = "mech_control", category = "dlc", permission = "DLC.mech", description = "控制己方机械体（MechControl false：仅操控调度，不修复）", implemented = true },
            new ToolDef { name = "mech_repair", category = "dlc", permission = "DLC.mech", description = "修复受损的己方机械体（MechControl true：在控制的同时执行修复）", implemented = true },
            new ToolDef { name = "mech_haul", category = "dlc", permission = "DLC.mech", description = "命令机械体去搬运附近的物品", implemented = true },
            new ToolDef { name = "mech_disconnect", category = "dlc", permission = "DLC.mech_destructive", description = "断开机械体与己方的连接（破坏性，会使其脱离控制）", implemented = true },
            new ToolDef { name = "mech_disassemble", category = "dlc", permission = "DLC.mech_destructive", description = "拆解机械体回收资源（破坏性操作）", implemented = true },
            new ToolDef { name = "mech_autorepair", category = "dlc", permission = "DLC.mech", description = "开启/执行机械体的自动修复", implemented = true },
            new ToolDef { name = "mech_carrier_release", category = "dlc", permission = "DLC.mech", description = "释放机械体搬运者携带的物品", implemented = true },
            new ToolDef { name = "mech_escort", category = "dlc", permission = "DLC.mech", description = "让机械体护送指定目标（target 为护送对象）", implemented = true },
            new ToolDef { name = "mech_bill", category = "dlc", permission = "DLC.mech", description = "为机械体添加/处理生产或维护单据（target 指定项）", implemented = true },
            new ToolDef { name = "pollution_area", category = "dlc", permission = "DLC.pollution", description = "处理污染区域：amount>0 清理/设定污染区，否则查询", implemented = true },
            new ToolDef { name = "scanner_init", category = "dlc", permission = "DLC.device", description = "启动机械扫描仪进行扫描", implemented = true },
            new ToolDef { name = "scanner_cancel", category = "dlc", permission = "DLC.device", description = "取消正在进行的扫描仪扫描", implemented = true },
            new ToolDef { name = "dlc_enter_device", category = "dlc", permission = "DLC.device", description = "进入指定 DLC 装置（target 为装置名）", implemented = true },
            new ToolDef { name = "mech_ripscan", category = "dlc", permission = "DLC.ripscan", description = "对机械体执行深度/侵入式扫描（ripscan）", implemented = true },
            new ToolDef { name = "psyfocus_target", category = "dlc", permission = "DLC.care", description = "设定冥想/精神力焦点目标（amount 为数值或等级）", implemented = true },
            new ToolDef { name = "hemogen_target", category = "dlc", permission = "DLC.care", description = "设定血原质（hemogen）相关目标（amount 为数值）", implemented = true },
            new ToolDef { name = "deathrest_auto", category = "dlc", permission = "DLC.care", description = "开启死眠（deathrest）自动管理", implemented = true },
            new ToolDef { name = "dlc_assign", category = "dlc", permission = "DLC.care", description = "把伙伴指派到指定建筑/床位（target 为建筑名）", implemented = true },
            new ToolDef { name = "ideology_role", category = "dlc", permission = "DLC.role", description = "为伙伴指派文化/意识形态角色（target 为角色名）", implemented = true },
            new ToolDef { name = "dlc_ability_cell", category = "dlc", permission = "DLC.ability", description = "在指定地图格施放能力（target 为能力名，x/z 为目标格）", implemented = true },
            new ToolDef { name = "dlc_ability_pair", category = "dlc", permission = "DLC.ability", description = "dlc_ability_pair", implemented = false },
            new ToolDef { name = "ghoul_infuse", category = "dlc", permission = "DLC.medical", description = "为食尸鬼注入/灌输物质（target 指定注入项）", implemented = true },
            new ToolDef { name = "ghoul_move", category = "dlc", permission = "DLC.ghoul", description = "命令食尸鬼移动到坐标 x,z", implemented = true },
            new ToolDef { name = "ghoul_attack", category = "dlc", permission = "DLC.ghoul", description = "命令食尸鬼攻击最近的敌人", implemented = true },
            new ToolDef { name = "ghoul_feed", category = "dlc", permission = "DLC.ghoul", description = "命令食尸鬼进食（啃食尸体/目标）", implemented = true },
            new ToolDef { name = "ghoul_rest", category = "dlc", permission = "DLC.ghoul", description = "命令食尸鬼休息/休眠", implemented = true },
            new ToolDef { name = "ghoul_undraft", category = "dlc", permission = "DLC.ghoul", description = "让食尸鬼解除征召（恢复正常状态）", implemented = true },
            new ToolDef { name = "dlc_prioritize", category = "dlc", permission = "DLC.maintenance", description = "提升指定 DLC 工作/维护的优先级（target 为工作名）", implemented = true },
            new ToolDef { name = "dlc_status", category = "dlc", permission = "DLC.query", description = "查询殖民地机械体与食尸鬼数量等 DLC 状态", implemented = true },
            new ToolDef { name = "dlc_inspect", category = "dlc", permission = "DLC.query", description = "查看附近指定 DLC 目标（target）的详情", implemented = true },
            new ToolDef { name = "mech_mode", category = "dlc", permission = "DLC.mech", description = "设定机械体工作模式（target/action 为模式名）", implemented = true },
            new ToolDef { name = "mech_group", category = "dlc", permission = "DLC.mech", description = "将机械体编入/管理指定分组（target 为组名）", implemented = true },
            new ToolDef { name = "mech_charge", category = "dlc", permission = "DLC.mech", description = "命令机械体充能/充电", implemented = true },
            new ToolDef { name = "mech_move", category = "dlc", permission = "DLC.mech", description = "命令机械体移动到坐标 x,z", implemented = true },
            new ToolDef { name = "mech_attack", category = "dlc", permission = "DLC.mech", description = "命令机械体攻击最近的敌人", implemented = true },
            new ToolDef { name = "mech_undraft", category = "dlc", permission = "DLC.mech", description = "让机械体解除征召", implemented = true },
            new ToolDef { name = "entity_contain", category = "dlc", permission = "DLC.contain", description = "收容/限制指定实体（target 为实体名）", implemented = true },
            new ToolDef { name = "entity_study", category = "dlc", permission = "DLC.study", description = "研究已收容的实体（target 为实体名）", implemented = true },
            new ToolDef { name = "fishing_zone", category = "dlc", permission = "DLC.fishing", description = "在附近创建捕鱼区", implemented = true },
            new ToolDef { name = "fishing_config", category = "dlc", permission = "DLC.fishing", description = "配置捕鱼区参数（amount 为数值，如捕鱼量/上限）", implemented = true },
            new ToolDef { name = "refuel_config", category = "dlc", permission = "DLC.refuel", description = "配置燃料补充（target 为设备名，amount 为数量）", implemented = true },
            new ToolDef { name = "dlc_options", category = "dlc", permission = "DLC.query", description = "查看指定 DLC 目标的可用选项（target 为目标名）", implemented = true },
            new ToolDef { name = "dlc_interact", category = "dlc", permission = "DLC.interact", description = "与指定 DLC 目标交互（target 为目标名）", implemented = true },
            new ToolDef { name = "mech_boss_options", category = "dlc", permission = "DLC.query", description = "查看机械首领相关选项", implemented = true },
            new ToolDef { name = "mech_boss_call", category = "dlc", permission = "DLC.boss", description = "召唤/呼叫机械首领", implemented = true },
            new ToolDef { name = "dlc_ability", category = "dlc", permission = "DLC.ability", description = "列出该殖民者可用的能力（不施放，施放用 dlc_ability_cell/pair）", implemented = true },
            new ToolDef { name = "work_priorities", category = "pawns", permission = "C.work", description = "按 target 批量应用/设定伙伴的工作优先级", implemented = true },
            new ToolDef { name = "plan", category = "control", permission = "none", description = "规划初始基地布局（与 build_perimeter 实为同一动作：规划开局基地；stuff 为可选建材）", implemented = true },
            new ToolDef { name = "no_action", category = "control", permission = "none", description = "本轮不做任何动作（空操作）", implemented = true },
            new ToolDef { name = "say", category = "communication", permission = "none", description = "让伙伴说一句话（text 为要说的内容）并在屏幕气泡显示", implemented = true },
            new ToolDef { name = "request_player", category = "communication", permission = "none", description = "向玩家发出求助/请求消息（text 为内容）", implemented = true },
            new ToolDef { name = "note_add", category = "memory", permission = "none", description = "向长期记忆添加一条笔记（text 为内容）", implemented = true },
            new ToolDef { name = "note_read", category = "memory", permission = "none", description = "读取并显示已存的笔记", implemented = true },
            new ToolDef { name = "colonist_status", category = "inspection", permission = "COLONIST_STATUS", description = "查看殖民地居民状态（信息已在系统上下文，调用仅确认）", implemented = true },
            new ToolDef { name = "quest_list", category = "inspection", permission = "QUEST_LIST", description = "列出当前所有任务及其状态", implemented = true },
            new ToolDef { name = "quest_detail", category = "inspection", permission = "QUEST_DETAIL", description = "查看指定任务的详情（target 为任务名关键词）", implemented = true },
            new ToolDef { name = "note_done", category = "memory", permission = "none", description = "删除/标记完成一条笔记（text 或 target 指定）", implemented = true },
            new ToolDef { name = "map_scan", category = "inspection", permission = "MAP_SCAN", description = "扫描地图状态（信息已在系统上下文，调用仅确认）", implemented = true },
            new ToolDef { name = "guide_done", category = "progress", permission = "none", description = "标记某攻略已完成并记入长期记录（text/target 为攻略名）", implemented = true },
            new ToolDef { name = "preset_build", category = "building", permission = "PRESET", description = "按房间预设真正建造（会触发规划/放置蓝图；preset 为预设名，stuff 为可选建材）", implemented = true },
            new ToolDef { name = "preset_done", category = "progress", permission = "PRESET_DONE", description = "仅标记某房间预设已建成并记入长期记录（不建造；真建造用 preset_build）", implemented = true },
            new ToolDef { name = "preset_retry", category = "building", permission = "PRESET_RETRY", description = "重试建造某房间预设（preset/target 为预设名）", implemented = true },
            new ToolDef { name = "move_all", category = "pawn", permission = "M", description = "move_all", implemented = false },
            new ToolDef { name = "draft", category = "combat", permission = "D", description = "征召伙伴进入战斗状态", implemented = true },
            new ToolDef { name = "attack_all", category = "combat", permission = "A", description = "让伙伴攻击最近的敌人", implemented = true },
            new ToolDef { name = "build_room", category = "building", permission = "Q", description = "按房间预设建造一个房间（preset 为预设名，stuff 为可选建材）", implemented = true },
            new ToolDef { name = "build", category = "building", permission = "B", description = "按预设建造建筑（preset 为预设名，stuff 为可选建材）", implemented = true },
            new ToolDef { name = "build_perimeter", category = "building", permission = "F", description = "规划初始基地布局（与 plan 实为同一动作：规划开局基地，非独立围墙；stuff 为可选建材）", implemented = true },
            new ToolDef { name = "grow_fertile", category = "zone", permission = "G", description = "grow_fertile", implemented = false },
            new ToolDef { name = "grow_rectangle", category = "zone", permission = "G", description = "grow_rectangle", implemented = false },
            new ToolDef { name = "stockpile", category = "zone", permission = "S", description = "在伙伴附近创建普通储存区", implemented = true },
            new ToolDef { name = "dump_stockpile", category = "zone", permission = "S", description = "在伙伴附近创建倾倒储存区（垃圾区）", implemented = true },
            new ToolDef { name = "production_add", category = "production", permission = "P", description = "为工作台添加生产单据（target 为产品名，amount 为数量）", implemented = true },
            new ToolDef { name = "research", category = "research", permission = "R", description = "设定当前研究项目（target 为研究名）", implemented = true },
            new ToolDef { name = "designate_area", category = "designation", permission = "T.<action>", description = "designate_area", implemented = false },
            new ToolDef { name = "mine_ore_vein", category = "designation", permission = "ORE", description = "mine_ore_vein", implemented = false },
            new ToolDef { name = "designate_target", category = "designation", permission = "X.<action>", description = "designate_target", implemented = false },
            new ToolDef { name = "direct_job", category = "pawn", permission = "J.<action>", description = "direct_job", implemented = false },
            new ToolDef { name = "timetable_all", category = "pawn_settings", permission = "C.timetable", description = "为伙伴设定全天作息表（target/action 为作息方案）", implemented = true },
            new ToolDef { name = "medical_care", category = "pawn_settings", permission = "C.medical", description = "设定伙伴的医疗护理等级（target 为 best|normal|herbal|none）", implemented = true },
            new ToolDef { name = "assign_policy", category = "pawn_settings", permission = "C.policy", description = "assign_policy", implemented = false },
            new ToolDef { name = "gear", category = "pawn", permission = "C.gear", description = "为伙伴自动装备远程武器", implemented = true },
            new ToolDef { name = "roof", category = "zone", permission = "C.roof", description = "roof", implemented = false },
            new ToolDef { name = "home_area", category = "zone", permission = "C.home", description = "扩展伙伴周围的家园区域", implemented = true },
            new ToolDef { name = "storage_priority", category = "storage", permission = "C.storepriority", description = "设置储存区优先级（target 为优先级名/等级）", implemented = true },
            new ToolDef { name = "storage_allow", category = "storage", permission = "C.storeallow", description = "storage_allow", implemented = false },
            new ToolDef { name = "storage_clear", category = "storage", permission = "C.storeclear", description = "storage_clear", implemented = false },
            new ToolDef { name = "storage_delete_dump", category = "storage", permission = "C.storedelete", description = "storage_delete_dump", implemented = false },
            new ToolDef { name = "prisoner_recruit", category = "prisoner", permission = "C.prisoner", description = "尝试招募当前囚犯", implemented = true },
            new ToolDef { name = "prisoner_release", category = "prisoner", permission = "C.prisoner", description = "释放当前囚犯", implemented = true },
            new ToolDef { name = "prisoner_interaction", category = "prisoner", permission = "C.prisoner", description = "设定囚犯互动模式（target/action 如 Recruit/Release）", implemented = true },
            new ToolDef { name = "bed_mode", category = "building_settings", permission = "C.bed", description = "bed_mode", implemented = false },
            new ToolDef { name = "door_mode", category = "building_settings", permission = "C.door", description = "door_mode", implemented = false },
            new ToolDef { name = "deep_resource", category = "resource", permission = "C.deep", description = "deep_resource", implemented = false },
            new ToolDef { name = "timetable_hours", category = "pawn_settings", permission = "C.timetablehour", description = "设定伙伴某小时的作息（target 为小时0-23，action 为 sleep/work/joy/meditate）", implemented = true },
            new ToolDef { name = "self_tend", category = "pawn_settings", permission = "C.selftend", description = "开启伙伴自我治疗（self tend）", implemented = true },
            new ToolDef { name = "hostility_response", category = "pawn_settings", permission = "C.hostility", description = "设定伙伴遇敌反应策略（target/action 为策略名）", implemented = true },
            new ToolDef { name = "allowed_area_assign", category = "zone", permission = "C.area", description = "把伙伴的活动区域设为指定区域（target 为区域名）", implemented = true },
            new ToolDef { name = "allowed_area_create", category = "zone", permission = "C.area_new", description = "新建一个活动区域（target 为区域名）", implemented = true },
            new ToolDef { name = "policy_create", category = "policy", permission = "C.policycreate", description = "policy_create", implemented = false },
            new ToolDef { name = "policy_edit", category = "policy", permission = "C.policyedit", description = "policy_edit", implemented = false },
            new ToolDef { name = "storage_category", category = "storage", permission = "C.storecategory", description = "storage_category", implemented = false },
            new ToolDef { name = "storage_dedicated", category = "storage", permission = "C.storededicated", description = "storage_dedicated", implemented = false },
            new ToolDef { name = "temperature", category = "building_settings", permission = "C.temp", description = "设定目标温度（amount 为目标温度）", implemented = true },
            new ToolDef { name = "auto_rebuild", category = "building_settings", permission = "C.rebuild", description = "auto_rebuild", implemented = false },
            new ToolDef { name = "home_area_auto", category = "zone", permission = "C.homeauto", description = "自动扩展家园区域范围", implemented = true },
            new ToolDef { name = "floor", category = "building", permission = "C.floor", description = "floor", implemented = false },
            new ToolDef { name = "power_conduit", category = "building", permission = "C.conduit", description = "power_conduit", implemented = false },
            new ToolDef { name = "hidden_conduit", category = "building", permission = "C.hiddenconduit", description = "hidden_conduit", implemented = false },
            new ToolDef { name = "defense", category = "combat", permission = "C.defense", description = "defense", implemented = false },
            new ToolDef { name = "surgery", category = "medical", permission = "C.surgery", description = "为伙伴添加手术单据（target 为手术/目标，text 为补充说明）", implemented = true },
            new ToolDef { name = "animal_train", category = "animal", permission = "C.animal", description = "训练指定动物（target/text 为动物或训练项）", implemented = true },
            new ToolDef { name = "animal_release", category = "animal", permission = "C.animal", description = "释放指定动物", implemented = true },
            new ToolDef { name = "animal_flag", category = "animal", permission = "C.animal", description = "animal_flag", implemented = false },
            new ToolDef { name = "deep_drill_auto", category = "resource", permission = "C.deepauto", description = "deep_drill_auto", implemented = false },
            new ToolDef { name = "bill_config", category = "production", permission = "C.bill", description = "bill_config", implemented = false },
            new ToolDef { name = "bill_order", category = "production", permission = "C.billorder", description = "bill_order", implemented = false },
            new ToolDef { name = "ritual", category = "ideology", permission = "C.ritual", description = "ritual", implemented = false },
            new ToolDef { name = "culture_chairs", category = "ideology", permission = "C.culturechair", description = "culture_chairs", implemented = false },
            new ToolDef { name = "world_caravan", category = "world", permission = "WORLD.caravan", description = "world_caravan", implemented = false },
            new ToolDef { name = "world_move", category = "world", permission = "WORLD.move", description = "world_move", implemented = false },
            new ToolDef { name = "world_load", category = "world", permission = "WORLD.load", description = "world_load", implemented = false },
            new ToolDef { name = "world_launch", category = "world", permission = "WORLD.launch", description = "world_launch", implemented = false },
            new ToolDef { name = "world_trade_ui", category = "world", permission = "WORLD.trade", description = "world_trade_ui", implemented = false },
            new ToolDef { name = "world_trade", category = "world", permission = "WORLD.trade", description = "world_trade", implemented = false },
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

        // 三个（其实是五个）Execute 入口里真正有 case / if 的工具名硬编码集合。
        // 与 All 求差集：登记但没实现的，就是死工具。
        private static readonly HashSet<string> ImplementedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // GameComponent_Companion.ExecuteBrainActions 主 switch
            "say", "follow_player", "move_to", "chop_nearest_tree", "harvest_nearest_berry",
            "haul_nearest", "treat_player", "rescue_player", "set_need", "add_mood",
            "add_affection", "draft", "attack_all", "undo_blueprints", "plan_starter_base",
            "plan_preset_room",
            // CompanionColonyTools.ExecuteColonyTool switch
            "set_work_priority", "set_timetable", "timetable_hours", "timetable", "timetable_all",
            "set_area", "area", "area_new", "allowed_area_assign", "allowed_area_create",
            "set_research", "add_bill", "set_medcare", "set_storage_priority", "set_temperature",
            "colonist_status", "map_scan", "note_add", "note_read", "note_done", "work_priorities",
            "gear", "tool_catalog", "plan", "build_perimeter", "preset_build", "build_room", "build",
            "production_add", "production", "research", "medical_care", "medical", "storage_priority",
            "storage", "temperature", "hostility_response", "self_tend", "prisoner_recruit",
            "prisoner_release", "prisoner_interaction", "animal_train", "animal_release", "surgery",
            "no_action", "home_area_auto", "request_player", "stockpile", "dump_stockpile",
            "grow_zone", "home_area",
            // CompanionDlcTools.ExecuteDlcTool switch
            // 注：dlc_ability_pair 有意移除——底层与 dlc_ability_cell 逻辑完全相同，无双目标语义，暂标死工具避免误导模型。
            "dlc_features", "dlc_status", "dlc_inspect", "dlc_options", "mech_boss_options",
            "mech_boss_call", "mech_control", "mech_repair", "mech_haul", "mech_disconnect",
            "mech_disassemble", "mech_autorepair", "mech_carrier_release", "mech_escort", "mech_bill",
            "mech_mode", "mech_group", "mech_charge", "mech_move", "mech_attack", "mech_undraft",
            "pollution_area", "scanner_init", "scanner_cancel", "dlc_enter_device", "mech_ripscan",
            "psyfocus_target", "hemogen_target", "deathrest_auto", "dlc_assign", "ideology_role",
            "dlc_ability", "dlc_ability_cell", "ghoul_infuse", "ghoul_move",
            "ghoul_attack", "ghoul_feed", "ghoul_rest", "ghoul_undraft", "dlc_prioritize",
            "entity_contain", "entity_study", "fishing_zone", "fishing_config", "refuel_config",
            "dlc_interact",
            // CompanionDevTools.ExecuteDevTool switch
            "dev_heal", "dev_restore", "dev_kill", "dev_spawn", "dev_set_skill", "dev_max_skills",
            "dev_teleport", "dev_research_all", "dev_weather_clear", "dev_mode",
            // CompanionGuides.ExecuteGuideTool (if a.tool == ...)
            "guide_progress", "guide_start", "guide_next", "guide_list", "guide_read", "guide_done",
            "quest_list", "quest_detail", "preset_done", "preset_retry",
        };

        // 校验：列出「登记但未实现」的死工具（Catalog 有、实现集合里没有）。
        public static List<string> Validate()
        {
            List<string> dead = new List<string>();
            foreach (ToolDef t in All)
            {
                if (!ImplementedNames.Contains(t.name)) dead.Add(t.name);
            }
            return dead;
        }

        // 校验并同步每项的 implemented 标志（以实际实现集合为准），返回死工具名单。
        public static List<string> ValidateAndSync()
        {
            List<string> dead = new List<string>();
            foreach (ToolDef t in All)
            {
                t.implemented = ImplementedNames.Contains(t.name);
                if (!t.implemented) dead.Add(t.name);
            }
            if (dead.Count > 0)
                Log.Message("[RimCompanion] 工具目录校验：登记未实现（死工具）共 " + dead.Count + " 个：" + string.Join(", ", dead.ToArray()));
            return dead;
        }

        private static bool loggedDeadTools = false;

        // 启动期调用一次：先按实现集合回写 implemented，再把死工具名单 Log.Message/Log.Warning 各打一次，
        // 之后不再重复打印。返回死工具名单，方便调用方或调试静态取用。
        public static List<string> LogDeadToolsOnce()
        {
            List<string> dead = ValidateAndSync();
            if (!loggedDeadTools)
            {
                loggedDeadTools = true;
                if (dead.Count > 0)
                    Log.Warning("[RimCompanion] 已从可见工具面隔离 " + dead.Count + " 个死工具（implemented=false，不计入 function calling schema）：" + string.Join(", ", dead.ToArray()));
                else
                    Log.Message("[RimCompanion] 工具目录校验：无死工具，全部登记项均已实现。");
            }
            return dead;
        }

        // 按外部渠道权限过滤并生成 OpenAI function-calling 的 tools 数组 JSON 字符串。
        // 只包含 implemented==true 的工具；includeColony 控制 colony 及普通工具，includeDev 控制 dev_* 工具。
        public static string BuildToolsJson(bool includeColony, bool includeDev)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("[");
            bool first = true;
            foreach (ToolDef t in All)
            {
                if (!t.implemented) continue;
                // 双重保险：implemented 标志漂移时，以 ImplementedNames 为最终权威；死工具一律不进 schema。
                if (!ImplementedNames.Contains(t.name)) continue;
                if (!includeColony && IsColonyTool(t)) continue;
                if (!includeDev && IsDevTool(t)) continue;
                if (!first) sb.Append(",");
                first = false;
                sb.Append("{\"type\":\"function\",\"function\":{\"name\":\"").Append(EscapeJson(t.name)).Append("\",");
                sb.Append("\"description\":\"").Append(EscapeJson(string.IsNullOrEmpty(t.description) ? t.name : t.description)).Append("\",");
                sb.Append("\"parameters\":{\"type\":\"object\",\"properties\":{");
                AppendParams(sb, t.name);
                sb.Append("},\"required\":[\"tool\"]}}");
            }
            sb.Append("]");
            return sb.ToString();
        }

        private static bool IsDevTool(ToolDef t)
        {
            return !string.IsNullOrEmpty(t.name) && t.name.StartsWith("dev_", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsColonyTool(ToolDef t)
        {
            // dev 单独由 includeDev 控制；这里把「殖民地/建造/生产/医疗/囚犯/动物」等归为 colony。
            if (IsDevTool(t)) return false;
            string c = t.category ?? "";
            return c == "pawns" || c == "pawn" || c == "pawn_settings" || c == "control"
                || c == "building" || c == "building_settings" || c == "zone" || c == "combat"
                || c == "production" || c == "research" || c == "storage" || c == "prisoner"
                || c == "animal" || c == "medical" || c == "ideology" || c == "world"
                || c == "designation" || c == "policy" || c == "resource" || c == "inspection"
                || c == "dlc";
        }

        // 按工具名给出参数 schema（字段名与 BrainAction / 各 switch 读取的一致）。
        private static void AppendParams(StringBuilder sb, string name)
        {
            switch (name)
            {
                case "say":
                case "request_player":
                case "note_add":
                case "note_done":
                case "guide_done":
                case "preset_done":
                    Prop(sb, "text", "string", "要说的或要记录的文本"); break;
                case "move_to":
                case "dev_teleport":
                case "mech_move":
                case "ghoul_move":
                    Prop(sb, "x", "integer", "地图 X 坐标"); Prop(sb, "z", "integer", "地图 Z 坐标"); break;
                case "set_work_priority":
                case "add_bill":
                case "production_add":
                case "production":
                case "dev_spawn":
                case "dev_set_skill":
                    Prop(sb, "target", "string", "目标名"); Prop(sb, "amount", "number", "数量/等级"); break;
                case "set_timetable":
                case "timetable_hours":
                    Prop(sb, "target", "string", "小时(0-23)或时间点"); Prop(sb, "action", "string", "sleep/work/joy/meditate/anything"); break;
                case "set_temperature":
                case "temperature":
                    Prop(sb, "amount", "number", "目标温度"); break;
                case "plan_preset_room":
                case "preset_build":
                case "build_room":
                case "build":
                case "preset_retry":
                    Prop(sb, "preset", "string", "房间预设名"); Prop(sb, "stuff", "string", "建材(木/钢/石/玻璃,可选)"); break;
                case "plan_starter_base":
                case "plan":
                case "build_perimeter":
                    Prop(sb, "stuff", "string", "建材(木/钢/石/玻璃,可选)"); break;
                case "treat_player":
                case "set_medcare":
                case "medical_care":
                case "medical":
                    Prop(sb, "care", "string", "护理等级"); Prop(sb, "target", "string", "护理等级(best|normal|herbal|none)"); break;
                case "set_need":
                    Prop(sb, "need", "string", "mood|food|rest|joy"); Prop(sb, "amount", "number", "0-100"); break;
                case "add_mood":
                    Prop(sb, "amount", "number", "-99..99"); Prop(sb, "durationDays", "integer", "1..5"); Prop(sb, "text", "string", "心情名"); break;
                case "add_affection":
                    Prop(sb, "amount", "number", "-5..5"); break;
                case "note_read":
                case "colonist_status":
                case "map_scan":
                case "work_priorities":
                case "gear":
                case "stockpile":
                case "dump_stockpile":
                case "home_area":
                case "home_area_auto":
                case "draft":
                case "attack_all":
                case "follow_player":
                case "chop_nearest_tree":
                case "harvest_nearest_berry":
                case "haul_nearest":
                case "rescue_player":
                case "undo_blueprints":
                case "no_action":
                    break; // 无参数
                default:
                    Prop(sb, "target", "string", "目标 / 名称（可选）");
                    Prop(sb, "action", "string", "动作参数（可选）");
                    Prop(sb, "amount", "number", "数值（可选）");
                    break;
            }
            // 始终允许 tool 字段，方便模型显式回填工具名。
            if (sb.Length > 0 && sb[sb.Length - 1] != '{') sb.Append(",");
            Prop(sb, "tool", "string", "工具名（与函数名一致）");
        }

        private static void Prop(StringBuilder sb, string name, string type, string desc)
        {
            if (sb.Length > 0 && sb[sb.Length - 1] != '{') sb.Append(",");
            sb.Append("\"").Append(name).Append("\":{\"type\":\"").Append(type)
              .Append("\",\"description\":\"").Append(EscapeJson(desc)).Append("\"}");
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else
                            sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
