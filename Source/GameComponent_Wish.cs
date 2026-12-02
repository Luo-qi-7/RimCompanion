using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using Verse;
using UnityEngine;

namespace RimCompanion
{
    // 心愿系统（Wish / Aspiration）：代码列候选 → 模型挑一个 → 代码判定达成 → 落空累加失望值。
    // 独立 partial 文件，避免踩他人正在改的文件；compile17.py 按 Source/*.cs 通配自动编译。
    // 持久化：为避免 Scribe_Deep 自定义类难题，currentWish 与候选历史平铺成 primitive 字段。
    public partial class GameComponent_Companion
    {
        // ===== 当前心愿（平铺字段，便于 Scribe_Values） =====
        public bool wishActive = false;
        public string wishDesc = "";
        public string wishCategory = "";
        public string wishJudgeHint = "";
        public string wishId = "";
        public int wishCreatedTick = 0;
        public int wishDeadlineTick = 0;
        public int wishStatus = 0; // 0进行中 1达成 2落空

        // ===== 7 类真实可检测心愿的参数（平铺字段，Scribe 一致） =====
        // wishDefName：ThingDef / JoyKindDef / GameConditionDef / SkillDef 的 defName（按类别取用）
        public string wishDefName = "";
        // wishTargetFloat：阈值（房间印象分）或小时数等浮点目标
        public float wishTargetFloat = 0f;
        // wishTargetInt：技能目标等级 / Havething 堆叠数等整数目标
        public int wishTargetInt = 0;

        // 判定用支撑状态（不持久化也可以，但持久化更稳，避免读档时判定状态丢失）
        // Accompany：当天累计同处时长（tick），跨天重置
        private int wishAccompanyAccumTicks = 0;
        private int wishAccompanyDay = -1;
        // DoTogether：自心愿生成以来，是否真的在「同一 joy 活动」里共处够时长
        private int wishDoTogetherStartTick = -1;
        // Eat：最近一次检测到的她进食 tick + defName（记录“她刚吃过目标食物”）
        private int wishLastAteTick = -1;
        private string wishLastAteDef = "";
        // Condition：最近一次检测到对应天象+她户外清醒的 tick
        private int wishConditionSeenTick = -1;

        // 最近一次“随口提一句心愿”的轻量台词用、以及避免重复的记录
        public List<string> wishHistory = new List<string>();
        // 最近一次 candidates 的 category 列表，用于兜底选第一个
        private List<string> wishLastCandidates = new List<string>();

        private readonly object wishLock = new object();
        private bool wishPickBusy = false;
        private string wishPickError = null;

        // 线程安全：异步挑选结果只入队，主线程 Tick 落地 ApplyPickedWish
        private bool wishApplyPending = false;
        private WishCand wishApplyCand = null;
        private string wishApplyHint = null;

        // 户外/安静类判定用的小型状态跟踪
        private int wishQuietStartTick = -1;   // 开始连续无战斗的 tick
        private int wishOutdoorStartTick = -1; // 开始连续户外共处 tick
        private int wishCombatStartTick = -1;  // 战斗后开始连续安全的 tick
        private int wishCombatFoughtTick = -1; // 最近一次真实战斗（危险升到>=2）的 tick

        // =========================================================
        // 持久化
        // =========================================================
        private void ExposeWish()
        {
            Scribe_Values.Look(ref wishActive, "wishActive", false);
            Scribe_Values.Look(ref wishDesc, "wishDesc", "");
            Scribe_Values.Look(ref wishCategory, "wishCategory", "");
            Scribe_Values.Look(ref wishJudgeHint, "wishJudgeHint", "");
            Scribe_Values.Look(ref wishId, "wishId", "");
            Scribe_Values.Look(ref wishCreatedTick, "wishCreatedTick", 0);
            Scribe_Values.Look(ref wishDeadlineTick, "wishDeadlineTick", 0);
            Scribe_Values.Look(ref wishStatus, "wishStatus", 0);
            Scribe_Values.Look(ref wishDefName, "wishDefName", "");
            Scribe_Values.Look(ref wishTargetFloat, "wishTargetFloat", 0f);
            Scribe_Values.Look(ref wishTargetInt, "wishTargetInt", 0);
            Scribe_Values.Look(ref wishAccompanyAccumTicks, "wishAccompanyAccumTicks", 0);
            Scribe_Values.Look(ref wishAccompanyDay, "wishAccompanyDay", -1);
            Scribe_Values.Look(ref wishDoTogetherStartTick, "wishDoTogetherStartTick", -1);
            Scribe_Values.Look(ref wishLastAteTick, "wishLastAteTick", -1);
            Scribe_Values.Look(ref wishLastAteDef, "wishLastAteDef", "");
            Scribe_Values.Look(ref wishConditionSeenTick, "wishConditionSeenTick", -1);
            Scribe_Collections.Look(ref wishHistory, "wishHistory", LookMode.Value);
            if (wishHistory == null) wishHistory = new List<string>();
            if (wishLastCandidates == null) wishLastCandidates = new List<string>();
        }

        // =========================================================
        // 1) 候选生成：用真实殖民地状态动态生成 5~8 个候选
        // =========================================================
        private class WishCand
        {
            public string desc;
            public string category;
            public string judgeHint; // 给代码判定的提示（类别判定主走 category，此字段补充描述）
            // 7 类真实判定用的参数
            public string defName = "";
            public float targetFloat = 0f;
            public int targetInt = 0;
        }

        // 好感等级中文名（说明用，喂给模型让它更懂当前关系）
        private static string AffectionTierName(float aff)
        {
            if (aff < 20f) return "陌生";
            if (aff < 40f) return "相识";
            if (aff < 60f) return "亲近";
            if (aff < 80f) return "喜欢";
            return "深爱";
        }

        private List<WishCand> BuildWishCandidates()
        {            List<WishCand> list = new List<WishCand>();
            Pawn companion = GetCompanion();
            Pawn protagonist = GetProtagonist();
            Map map = Find.CurrentMap;
            if (map == null) map = companion == null ? null : companion.Map;

            // --- 类别 1：combat_relief —— 最近是否打过仗 ---
            bool recentCombat = false;
            if (map != null && map.dangerWatcher != null && (int)map.dangerWatcher.DangerRating >= 2)
                recentCombat = true;
            if (recentCombat)
                list.Add(new WishCand { desc = "想要平静的一天", category = "combat_relief", judgeHint = "战斗结束、主角存活且地图无威胁" });

            // --- 类别 2：companionship —— 主角心情低 / 孤单 ---
            float protectorMood = 0.5f;
            if (protagonist != null && protagonist.needs != null && protagonist.needs.mood != null)
                protectorMood = protagonist.needs.mood.CurLevel;
            // 注意：判断的是「她」对主角的好感（不是主角对她的好感），故用 companion。
            float wishAffection = companion != null ? GetAffection(companion) : 0f;
            if (protagonist != null && (protectorMood < 0.55f || wishAffection < 60f))
                list.Add(new WishCand { desc = "想让你开心点", category = "companionship", judgeHint = "主角心情回升且与同伴距离近、有互动" });

            // --- 类别 3：outdoor —— 天气好 / 白天 ---
            bool goodWeather = map != null && map.weatherManager != null &&
                map.weatherManager.curWeather != null &&
                (map.weatherManager.curWeather.defName == null ||
                 (!map.weatherManager.curWeather.defName.Contains("Rain") &&
                  !map.weatherManager.curWeather.defName.Contains("Snow") &&
                  !map.weatherManager.curWeather.defName.Contains("Fog")));
            if (goodWeather)
                list.Add(new WishCand { desc = "想和你一起在户外待一会儿", category = "outdoor", judgeHint = "两人在户外共处足够时长" });

            // --- 类别 4：quiet —— 长期无战斗 ---
            if (!recentCombat)
                list.Add(new WishCand { desc = "想要安安静静的一整段日子", category = "quiet", judgeHint = "连续一段 tick 无战斗" });

            // --- 类别 5：gift —— 库存有花 / 有可赠的好东西 ---
            Thing flower = FindStockpiledFlower(map);
            if (flower != null)
                list.Add(new WishCand { desc = "想要一束花", category = "gift", judgeHint = "库存的花被主角取走或主角送礼" });

            // --- 类别 6：birthday / 节日（近似：换季或最近纪念日） ---
            if (protagonist != null && Find.TickManager != null)
            {
                int day = GenDate.DaysPassed;
                if (day > 0 && day % 8 == 0)
                    list.Add(new WishCand { desc = "想和你一起过个像样的日子", category = "celebration", judgeHint = "当天有共同经历事件或送礼互动" });
            }

            // --- 类别 7：sunset / 安静看天（时段：傍晚） ---
            if (map != null)
            {
                float hour = GenLocalDate.HourFloat(map);
                if (hour >= 17f && hour < 20f)
                    list.Add(new WishCand { desc = "想和你一起看日落", category = "companionship", judgeHint = "傍晚两人距离近并共处" });
            }

            // --- 类别 8：休息/饱腹（主角饥饿） ---
            if (protagonist != null && protagonist.needs != null && protagonist.needs.food != null &&
                protagonist.needs.food.CurLevelPercentage < 0.4f)
                list.Add(new WishCand { desc = "想吃顿热乎的饭", category = "gift", judgeHint = "主角吃饱或收到食物" });

            // =========================================================
            // 7 类真实可检测心愿（文档 §2）：生成时就做可行性过滤
            // =========================================================
            BuildDetectableWishCandidates(list, companion, protagonist, map);

            // 保底：至少保证有 companionship + quiet 两类
            if (list.Count < 2)
            {
                list.Add(new WishCand { desc = "想多陪陪你", category = "companionship", judgeHint = "主角与同伴距离近并有互动" });
                list.Add(new WishCand { desc = "想要安安静静的一天", category = "quiet", judgeHint = "连续一段 tick 无战斗" });
            }

            // 截断到 5~8 个
            if (list.Count > 8) list.RemoveRange(8, list.Count - 8);
            wishLastCandidates.Clear();
            for (int i = 0; i < list.Count; i++) wishLastCandidates.Add(list[i].category);
            return list;
        }

        // 找「库存里的花」：只统计已收获、堆叠在 stockpile/架子上的花卉类物品，
        // 不把地图上还长在地里的植物算进去（否则心愿一生成就判成“花没了=达成”）。
        private static Thing FindStockpiledFlower(Map map)
        {
            if (map == null) return null;
            List<Thing> all = map.listerThings.AllThings;
            for (int i = 0; i < all.Count; i++)
            {
                Thing t = all[i];
                if (t == null || t.def == null) continue;
                if (t.def.category != ThingCategory.Item) continue;      // 只要可堆叠物品，排除地里植物
                if (t.IsForbidden(Faction.OfPlayer)) continue;
                if (t.def.defName == null) continue;
                string dn = t.def.defName;
                if (dn.IndexOf("Rose", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    dn.IndexOf("Flower", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    dn.IndexOf("Daylily", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    dn.IndexOf("Poppy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    dn.IndexOf("Bonsai", StringComparison.OrdinalIgnoreCase) >= 0)
                    return t;
            }
            return null;
        }

        // =========================================================
        // 7 类真实可检测心愿的候选生成（文档第六章 §2）
        // 全部用真实 RimWorld API 做可行性判定，不可行的不出，避免模型编「没研究的科技」。
        // =========================================================
        private void BuildDetectableWishCandidates(List<WishCand> list, Pawn companion, Pawn protagonist, Map map)
        {
            if (list == null || companion == null || map == null) return;

            // --- HaveThing：她还没有、但地图上确实存在的一件小物（花/雕塑/好武器） ---
            string haveDef = PickHaveThingTarget(companion, map, out string haveLabel);
            if (!string.IsNullOrEmpty(haveDef))
                list.Add(new WishCand
                {
                    desc = "想要" + haveLabel,
                    category = "have_thing",
                    judgeHint = "这件东西出现在她的随身/装备/卧室里",
                    defName = haveDef
                });

            // --- Eat：地图上存在可食用的好食物（精致套餐/巧克力等），她还没在近期吃 ---
            string eatDef = PickEatTarget(map, out string eatLabel);
            if (!string.IsNullOrEmpty(eatDef))
                list.Add(new WishCand
                {
                    desc = "想吃一次" + eatLabel,
                    category = "eat",
                    judgeHint = "她确实吃到了这种食物",
                    defName = eatDef
                });

            // --- RoomImpressive：她有自己卧室，且当前印象分未达阈值（有提升空间） ---
            if (companion.ownership != null && companion.ownership.OwnedRoom != null)
            {
                float cur = 0f;
                try { cur = companion.ownership.OwnedRoom.GetStat(RoomStatDefOf.Impressiveness); } catch { cur = 0f; }
                float goal = cur + 8f; // 比现状再提升一档才算「想要漂亮卧室」
                list.Add(new WishCand
                {
                    desc = "想要一个漂漂亮亮的卧室",
                    category = "room_impressive",
                    judgeHint = "她卧室印象分达到目标",
                    targetFloat = goal
                });
            }

            // --- DoTogether：地图上存在 JoyActivity（下棋/看天等）类设施，可一起做 ---
            if (MapHasJoyFacility(map))
                list.Add(new WishCand
                {
                    desc = "想和你一起做点什么、发发呆",
                    category = "do_together",
                    judgeHint = "两人同处同一 joy 活动且距离近、持续一段时间"
                });

            // --- Condition：地图当下/可能出现对应天象（极光/日蚀等），她能在户外看到 ---
            string condDef = PickConditionTarget(map, out string condLabel);
            if (!string.IsNullOrEmpty(condDef))
                list.Add(new WishCand
                {
                    desc = condLabel,
                    category = "condition",
                    judgeHint = "对应天象出现时她正好在户外清醒",
                    defName = condDef
                });

            // --- Skill：她某技能有基础但未满，值得「想学会/练好」 ---
            string skillDefName = PickSkillTarget(companion, out string skillLabel, out int skillGoal);
            if (!string.IsNullOrEmpty(skillDefName))
                list.Add(new WishCand
                {
                    desc = "想把" + skillLabel + "练到更高",
                    category = "skill",
                    judgeHint = "该技能达到目标等级",
                    defName = skillDefName,
                    targetInt = skillGoal
                });

            // --- Accompany：当天还没怎么相处时，出「今天多陪陪我」 ---
            int day = GenDate.DaysPassed;
            int accumToday = (wishAccompanyDay == day) ? wishAccompanyAccumTicks : 0;
            if (accumToday < 1 * GenDate.TicksPerHour) // 今天相处不足 1 小时才许这个愿
                list.Add(new WishCand
                {
                    desc = "今天多陪陪我嘛",
                    category = "accompany",
                    judgeHint = "当天同处累计达到目标小时数",
                    targetFloat = 3f // 目标 3 游戏小时
                });
        }

        // HaveThing 目标挑选：只从地图上实际存在、且她还不在身上的物品里挑；特性/信仰讨厌的花不出。
        private string PickHaveThingTarget(Pawn companion, Map map, out string label)
        {
            label = null;
            if (map == null) return null;
            List<Thing> all = map.listerThings.AllThings;
            for (int i = 0; i < all.Count; i++)
            {
                Thing t = all[i];
                if (t == null || t.def == null) continue;
                if (t.def.category != ThingCategory.Item) continue;
                if (t.def.defName == null) continue;
                if (t.IsForbidden(Faction.OfPlayer)) continue;
                string dn = t.def.defName;
                // 候选三类：「花/盆栽」「雕塑」「较好的武器」
                bool isFlower = dn.IndexOf("Rose", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                dn.IndexOf("Flower", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                dn.IndexOf("Daylily", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                dn.IndexOf("Poppy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                dn.IndexOf("Bonsai", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isSculpture = dn.IndexOf("Sculpture", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isFlower && !isSculpture) continue;
                // 可行性过滤：她讨厌花（特性/信仰）则不出花类
                if (isFlower && CompanionDislikesFlowers(companion)) continue;
                // 她身上/装备里已经有了 → 不再许「想要」
                if (PawnHasThing(companion, dn)) continue;
                label = t.def.label == null ? dn : t.def.label;
                return dn;
            }
            return null;
        }

        // 判断她是否已持有该 defName 物品（随身 / 装备 / 她的卧室里）
        private bool PawnHasThing(Pawn pawn, string defName)
        {
            if (pawn == null || string.IsNullOrEmpty(defName)) return false;
            // 装备
            if (pawn.equipment != null && pawn.equipment.Primary != null &&
                pawn.equipment.Primary.def != null && pawn.equipment.Primary.def.defName == defName)
                return true;
            // 随身携带（inventory 内嵌 container）
            try
            {
                if (pawn.inventory != null && pawn.inventory.innerContainer != null)
                {
                    foreach (Thing t in pawn.inventory.innerContainer)
                        if (t != null && t.def != null && t.def.defName == defName) return true;
                }
            }
            catch { }
            // 卧室里摆放的（她 ownership.OwnedRoom 内的可搬运/可移动物品）
            try
            {
                Room room = pawn.ownership != null ? pawn.ownership.OwnedRoom : null;
                Map pm = pawn.MapHeld;
                if (room != null && pm != null)
                {
                    foreach (Thing t in room.ContainedAndAdjacentThings)
                        if (t != null && t.def != null && t.def.defName == defName) return true;
                }
            }
            catch { }
            return false;
        }

        // 特性/信仰是否讨厌花（可行性过滤用）
        private bool CompanionDislikesFlowers(Pawn companion)
        {
            if (companion == null) return false;
            try
            {
                if (companion.story != null && companion.story.traits != null && companion.story.traits.allTraits != null)
                {
                    for (int i = 0; i < companion.story.traits.allTraits.Count; i++)
                    {
                        Trait t = companion.story.traits.allTraits[i];
                        if (t == null || t.Label == null) continue;
                        if (t.Label.Contains("厌") || t.Label.Contains("禁欲") || t.Label.Contains("Ascetic"))
                        {
                            // 苦行/禁欲者不喜欢装饰物
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        // Eat 目标挑选：地图上存在、可食用、且非生食、非药的食物 def
        private string PickEatTarget(Map map, out string label)
        {
            label = null;
            if (map == null) return null;
            List<Thing> all = map.listerThings.AllThings;
            for (int i = 0; i < all.Count; i++)
            {
                Thing t = all[i];
                if (t == null || t.def == null) continue;
                if (t.def.category != ThingCategory.Item) continue;
                if (t.def.defName == null) continue;
                if (!t.def.IsNutritionGivingIngestible) continue; // 必须是能给营养的食物
                if (t.def.IsDrug) continue;                        // 排除药
                if (t.def.ingestible == null) continue;
                // 只挑「好吃」的（preferability 较高）或具名的精致食物
                string dn = t.def.defName;
                bool fancy = dn.IndexOf("Meal", StringComparison.OrdinalIgnoreCase) >= 0
                          || dn.IndexOf("Chocolate", StringComparison.OrdinalIgnoreCase) >= 0
                          || dn.IndexOf("Fine", StringComparison.OrdinalIgnoreCase) >= 0
                          || dn.IndexOf("Lavish", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!fancy) continue;
                label = t.def.label == null ? dn : t.def.label;
                return dn;
            }
            return null;
        }

        // 地图上是否有 joy 类设施（下棋/看天/望远镜等）
        private bool MapHasJoyFacility(Map map)
        {
            if (map == null) return false;
            List<Thing> all = map.listerThings.AllThings;
            for (int i = 0; i < all.Count; i++)
            {
                Thing t = all[i];
                if (t == null || t.def == null) continue;
                if (t.def.defName == null) continue;
                string dn = t.def.defName;
                if (dn.IndexOf("Chess", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    dn.IndexOf("Poker", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    dn.IndexOf("Billiard", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    dn.IndexOf("Telescope", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    dn.IndexOf("TubeTelevision", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        // Condition 目标挑选：从可用 GameConditionDef 里挑一个「地图此刻有可能出现」的天象。
        // 优先极光（Aurora，且常在寒带/温带出现），其次日蚀等。
        private string PickConditionTarget(Map map, out string label)
        {
            label = null;
            if (map == null) return null;
            // 只有地图气候允许时，极光才可能出现（只在永久冻土/苔原/寒带等才有 Aurora）
            string[] prefer = new string[] { "Aurora", "Eclipse", "PsychicDrone" };
            for (int i = 0; i < prefer.Length; i++)
            {
                GameConditionDef def = DefDatabase<GameConditionDef>.GetNamedSilentFail(prefer[i]);
                if (def == null) continue;
                if (prefer[i] == "Aurora")
                {
                    // 可行性：仅当生物群系会出现极光才出此愿（避免沙漠/热带永远等不到）
                    if (map.Biome != null && map.Biome.defName != null &&
                        (map.Biome.defName.Contains("Tundra") || map.Biome.defName.Contains("Boreal") ||
                         map.Biome.defName.Contains("IceSheet") || map.Biome.defName.Contains("SeaIce")))
                        label = "想和你一起看一次极光";
                    else
                        continue;
                }
                else if (prefer[i] == "Eclipse")
                {
                    label = "想和你一起看一次日蚀";
                }
                else
                {
                    label = "想见识一次那种怪异的幽灵低语现象";
                }
                if (!string.IsNullOrEmpty(label)) return prefer[i];
            }
            return null;
        }

        // Skill 目标挑选：她某项有基础技能（Level 3~19），目标为当前 +2（封顶 20）
        private string PickSkillTarget(Pawn companion, out string label, out int goal)
        {
            label = null; goal = 0;
            if (companion == null || companion.skills == null || companion.skills.skills == null) return null;
            SkillRecord best = null;
            for (int i = 0; i < companion.skills.skills.Count; i++)
            {
                SkillRecord rec = companion.skills.skills[i];
                if (rec == null || rec.def == null) continue;
                if (rec.TotallyDisabled) continue;
                if (rec.Level < 3 || rec.Level >= 19) continue; // 太低学不会、太高许愿没意义
                // 只挑她擅长的相邻方向（ passions 非 none 更贴合「想练好」）
                if (best == null || rec.Level > best.Level) best = rec;
            }
            if (best == null) return null;
            label = best.def.skillLabel == null ? best.def.defName : best.def.skillLabel.CapitalizeFirst();
            goal = Mathf.Min(20, best.Level + 2);
            return best.def.defName;
        }

        private void TryPickWish()
        {
            if (RimCompanionMod.Settings == null || !RimCompanionMod.Settings.autoMode ||
                !RimCompanionMod.Settings.enableWhims) return;
            if (Find.TickManager == null || Find.CurrentMap == null) return;
            if (wishActive) return; // 已有进行中的心愿，不重复挑
            if (IsGrieving) return;  // 心碎/守丧期间不再生新心愿

            Pawn companion = GetCompanion();
            Pawn protagonist = GetProtagonist();
            if (companion == null || protagonist == null) return;
            if (companion.Dead || protagonist.Dead || !companion.Spawned) return;

            // 文档 §4：好感越高越常许愿。%3000(≈2天) 是基础检测频率，
            // 这里按好感做概率闸：好感 0→40%，好感 100→100%，线性。
            float aff = GetAffection(companion);
            float chance = 0.4f + Mathf.Clamp01(aff / 100f) * 0.6f;
            if (Rand.Value > chance) return;

            List<WishCand> cands = BuildWishCandidates();
            if (cands.Count == 0) return;

            string apiOk = RimCompanionMod.Settings.apiBaseUrl;
            string apiModel = RimCompanionMod.Settings.apiModel;

            // 没有 API 配置 → 直接本地兜底
            if (string.IsNullOrEmpty(apiOk) || string.IsNullOrEmpty(apiModel))
            {
                ApplyPickedWish(cands[0], null);
                return;
            }

            lock (wishLock)
            {
                if (wishPickBusy) return;
                wishPickBusy = true;
            }

            StringBuilder sb = new StringBuilder();
            sb.Append("候选心愿列表（从下面挑一个最贴合当前情境的，返回它的编号）：\n");
            for (int i = 0; i < cands.Count; i++)
                sb.Append("  id=" + i + "：" + cands[i].desc + " [category=" + cands[i].category + "]\n");
            sb.Append("\n当前情境：\n");
            sb.Append("主角：" + (protagonist != null ? protagonist.LabelShort : "未知") + "；");
            sb.Append("同伴：" + (companion != null ? companion.LabelShort : "未知") + "；");
            if (protagonist != null && protagonist.needs != null && protagonist.needs.mood != null)
                sb.Append("主角心情 " + protagonist.needs.mood.CurLevel.ToString("0.00") + "；");
            sb.Append("好感 " + (int)GetAffection(companion) + "（好感等级：" + AffectionTierName(GetAffection(companion)) + "）；");
            sb.Append("天数 " + GenDate.DaysPassed + "。\n\n");
            sb.Append("请严格只返回一个 JSON，不要其它文字：\n");
            sb.Append("{\"id\":<候选编号>,\"text\":\"<从列表里原样抄来的 desc>\",\"reason\":\"<为什么此刻最想要它，一句话>\"}");

            string prompt = sb.ToString();
            CompanionBrain.AskAsync(prompt, delegate (string content)
            {
                string wish = null, cat = null, hint = null;
                int pickedId = -1;
                try
                {
                    string t = content == null ? "" : content.Trim();
                    if (t.StartsWith("```"))
                    {
                        int f = t.IndexOf('\n');
                        int l = t.LastIndexOf("```", StringComparison.Ordinal);
                        if (f >= 0 && l > f) t = t.Substring(f + 1, l - f - 1).Trim();
                    }
                    int bi = t.IndexOf("{", StringComparison.Ordinal);
                    int ei = t.LastIndexOf("}", StringComparison.Ordinal);
                    if (bi >= 0 && ei > bi) t = t.Substring(bi, ei - bi + 1);
                    // 新骨架：id/text/reason；兼容旧键 wish/judgeHint
                    string idStr = ExtractRelationString(t, "id");
                    if (!string.IsNullOrEmpty(idStr)) int.TryParse(idStr, out pickedId);
                    wish = ExtractRelationString(t, "text");
                    if (string.IsNullOrEmpty(wish)) wish = ExtractRelationString(t, "wish");
                    cat = ExtractRelationString(t, "category");
                    hint = ExtractRelationString(t, "reason");
                    if (string.IsNullOrEmpty(hint)) hint = ExtractRelationString(t, "judgeHint");
                }
                catch { }

                // 优先按 id 命中；否则 desc 匹配；否则 category；否则兜底第一个
                WishCand matched = null;
                if (pickedId >= 0 && pickedId < cands.Count) matched = cands[pickedId];
                if (matched == null && !string.IsNullOrEmpty(wish))
                {
                    for (int i = 0; i < cands.Count; i++)
                        if (cands[i].desc == wish) { matched = cands[i]; break; }
                }
                if (matched == null && !string.IsNullOrEmpty(cat))
                {
                    for (int i = 0; i < cands.Count; i++)
                        if (cands[i].category == cat) { matched = cands[i]; break; }
                }
                if (matched == null) matched = cands[0];

                // 【线程安全】子线程只入队，主线程落地 ApplyPickedWish（内部用 Rand/TickManager）。
                lock (wishLock)
                {
                    wishApplyPending = true;
                    wishApplyCand = matched;
                    wishApplyHint = hint;
                    wishPickBusy = false;
                }
            }, delegate (string error)
            {
                // 模型失败：本地规则兜底——候选第一个（同样只入队）
                lock (wishLock)
                {
                    wishPickError = error;
                    wishPickBusy = false;
                    wishApplyPending = true;
                    wishApplyCand = cands.Count > 0 ? cands[0] : null;
                    wishApplyHint = null;
                }
            }, false, true, false);
        }

        // 主线程落地异步挑选结果。由主类 Tick 调用（建议 %3）。
        private void FlushWishApply()
        {
            WishCand cand;
            string hint;
            lock (wishLock)
            {
                if (!wishApplyPending) return;
                cand = wishApplyCand;
                hint = wishApplyHint;
                wishApplyPending = false;
                wishApplyCand = null;
                wishApplyHint = null;
            }
            if (cand == null) return;
            if (wishActive) return; // 期间已被其他心愿占用则丢弃
            ApplyPickedWish(cand, hint);
        }

        // 落成 active Wish
        private void ApplyPickedWish(WishCand cand, string modelHint)
        {
            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
            wishActive = true;
            wishDesc = cand.desc;
            wishCategory = cand.category;
            wishJudgeHint = string.IsNullOrEmpty(modelHint) ? cand.judgeHint : modelHint;
            wishId = "wish_" + tick;
            wishCreatedTick = tick;
            // 默认存活 7~10 游戏日随机（文档 §4：期限 7~10 天）
            int days = Rand.Range(7, 11);
            wishDeadlineTick = tick + days * GenDate.TicksPerDay;
            wishStatus = 0;
            // 7 类真实判定参数落地
            wishDefName = cand.defName == null ? "" : cand.defName;
            wishTargetFloat = cand.targetFloat;
            wishTargetInt = cand.targetInt;
            // 重置类别判定状态
            wishQuietStartTick = -1;
            wishOutdoorStartTick = -1;
            wishCombatStartTick = -1;
            wishCombatFoughtTick = -1;
            wishAccompanyAccumTicks = 0;
            wishAccompanyDay = GenDate.DaysPassed;
            wishDoTogetherStartTick = -1;
            wishConditionSeenTick = -1;
            // 注意：wishLastAteTick/wishLastAteDef 不重置，使用「心愿生成后」时间戳判定是否吃到

            Pawn companion = GetCompanion();
            if (companion != null)
            {
                string line = "我最近心里有个小心愿——" + cand.desc + "。";
                ShowBubble(companion, line);
                AddChat(companion.LabelShort + "：" + line);
            }
            if (wishHistory == null) wishHistory = new List<string>();
            wishHistory.Add(cand.desc);
            if (wishHistory.Count > 12) wishHistory.RemoveAt(0);
            AddEvent("（心愿）" + (companion == null ? "她" : companion.LabelShort) + "有了个心愿：" + cand.desc, 2);
        }

        // =========================================================
        // 3) 达成判定：每 %300 tick
        // =========================================================
        private void CheckWishFulfilled()
        {
            if (!wishActive || wishStatus != 0) return;
            if (Find.TickManager == null) return;
            int tick = Find.TickManager.TicksGame;

            Pawn companion = GetCompanion();
            Pawn protagonist = GetProtagonist();

            bool done = JudgeWishByCategory(companion, protagonist, tick);
            if (done)
            {
                wishStatus = 1;
                wishActive = false;
                Pawn c = GetCompanion();
                if (c != null)
                {
                    string line = "欸，我那个心愿……好像实现了耶。";
                    ShowBubble(c, line);
                    AddChat(c.LabelShort + "：" + line);
                    // 文档 §4：完成 心情 +8/3天、看法 +5~10、写长期记忆
                    AddMoodMemory(c, 8f, 3, "心愿达成：" + wishDesc);
                    AddAffection(c, Rand.Range(5f, 11f));
                }
                AddEvent("（心愿达成）" + wishDesc, 4);
                wishQuietStartTick = -1;
                wishOutdoorStartTick = -1;
                wishCombatStartTick = -1;
                wishCombatFoughtTick = -1;
                return;
            }

            // 4) 超时落空
            if (tick >= wishDeadlineTick)
            {
                wishStatus = 2;
                wishActive = false;
                AddDisappointment(1f); // 文档 §4：过期失望值 +1（阈值 3 触发闹别扭，约 3 次落空）
                Pawn c = GetCompanion();
                if (c != null)
                {
                    string line = "那个心愿……大概没机会了吧。";
                    ShowBubble(c, line);
                    AddChat(c.LabelShort + "：" + line);
                }
                AddEvent("（心愿落空）一个心愿落空了：" + wishDesc, 3);
                // 写一条短期记忆（扁平 memories）
                if (memories != null)
                {
                    memories.Add("心愿落空：" + wishDesc);
                    if (memories.Count > 40) memories.RemoveAt(0);
                }
                wishQuietStartTick = -1;
                wishOutdoorStartTick = -1;
                wishCombatStartTick = -1;
                wishCombatFoughtTick = -1;
            }
        }

        // 心愿最短「在途」时长：许愿后至少这么久才允许判定达成，
        // 防止刚生成就被瞬时条件判成达成（核心防松阀）。
        private const int WishMinActiveTicks = 60000; // 1 游戏日

        private bool JudgeWishByCategory(Pawn companion, Pawn protagonist, int tick)
        {
            // 防松阀：在途不足 1 天，一律不判达成（仍需存活校验）。
            if (tick - wishCreatedTick < WishMinActiveTicks) return false;

            if (companion == null || protagonist == null) return false;
            if (companion.Dead || protagonist.Dead) return false;
            switch (wishCategory)
            {
                case "companionship":
                    return JudgeCompanionship(companion, protagonist);

                case "gift":
                    return JudgeGift(companion, protagonist);

                case "outdoor":
                    return JudgeOutdoor(companion, protagonist, tick);

                case "quiet":
                    return JudgeQuiet(tick);

                case "combat_relief":
                    return JudgeCombatRelief(companion, protagonist);

                case "celebration":
                    return JudgeCelebration(companion, protagonist);

                // ===== 7 类真实可检测心愿（文档 §2） =====
                case "have_thing":
                    return JudgeHaveThing(companion);
                case "eat":
                    return JudgeEat(companion, tick);
                case "room_impressive":
                    return JudgeRoomImpressive(companion);
                case "do_together":
                    return JudgeDoTogether(companion, protagonist, tick);
                case "condition":
                    return JudgeCondition(companion, tick);
                case "skill":
                    return JudgeSkill(companion);
                case "accompany":
                    return JudgeAccompany(companion, protagonist, tick);

                default:
                    // 未知类别：退化成 companionship 判定
                    return JudgeCompanionship(companion, protagonist);
            }
        }

        private bool JudgeCompanionship(Pawn companion, Pawn protagonist)
        {
            if (!companion.Spawned || !protagonist.Spawned || companion.Map != protagonist.Map) return false;
            if (companion.Position.DistanceTo(protagonist.Position) > 5f) return false;
            // 要求主角心情确实回升（不再靠「有任意记忆事件」就过）
            if (protagonist.needs != null && protagonist.needs.mood != null &&
                protagonist.needs.mood.CurLevel >= 0.65f)
                return true;
            return false;
        }

        private bool JudgeGift(Pawn companion, Pawn protagonist)
        {
            // 优先：最近确实有「送礼/收花」类共同经历事件（文本命中）
            if (memMid != null)
            {
                for (int i = 0; i < memMid.Count; i++)
                {
                    MemEntry e = memMid[i];
                    if (e != null && e.tick > wishCreatedTick && e.text != null &&
                        (e.text.Contains("送") || e.text.Contains("礼物") || e.text.Contains("收到花") || e.text.Contains("收下")))
                        return true;
                }
            }
            // 不再「没有花就算达成」——必须真的有过上面的送礼事件。
            // 若心愿生成时本就无花，则此心愿靠事件达成，否则会自然超时落空。
            return false;
        }

        private bool JudgeOutdoor(Pawn companion, Pawn protagonist, int tick)
        {
            if (!companion.Spawned || !protagonist.Spawned || companion.Map != protagonist.Map) return false;
            if (companion.Position.Roofed(companion.Map) || protagonist.Position.Roofed(protagonist.Map))
            {
                wishOutdoorStartTick = -1;
                return false;
            }
            if (companion.Position.DistanceTo(protagonist.Position) > 8f)
            {
                wishOutdoorStartTick = -1;
                return false;
            }
            if (wishOutdoorStartTick < 0) wishOutdoorStartTick = tick;
            // 户外共处够 2 游戏小时
            return tick - wishOutdoorStartTick >= 2 * GenDate.TicksPerHour;
        }

        private bool JudgeQuiet(int tick)
        {
            Map map = Find.CurrentMap;
            bool atWar = map != null && map.dangerWatcher != null && (int)map.dangerWatcher.DangerRating >= 2;
            if (atWar) { wishQuietStartTick = -1; return false; }
            if (wishQuietStartTick < 0) wishQuietStartTick = tick;
            // 连续 1 游戏日无战斗
            return tick - wishQuietStartTick >= GenDate.TicksPerDay;
        }

        private bool JudgeCombatRelief(Pawn companion, Pawn protagonist)
        {
            Map map = Find.CurrentMap;
            if (map == null || map.dangerWatcher == null) return false;
            if (protagonist.Dead || protagonist.Downed) return false;
            bool safe = (int)map.dangerWatcher.DangerRating <= 1;
            if (!safe) { wishCombatStartTick = -1; return false; }
            // 不再「当前安全即达成」：要求自心愿生成后经历过至少一次威胁（有仗打），
            // 且此后连续安全满 2 游戏小时，才算真正「战斗后平静」。
            bool sawThreat = false;
            if (memMid != null)
            {
                for (int i = 0; i < memMid.Count; i++)
                {
                    MemEntry e = memMid[i];
                    if (e != null && e.tick > wishCreatedTick && e.text != null &&
                        (e.text.Contains("袭击") || e.text.Contains("战斗") || e.text.Contains("受伤") || e.text.Contains("敌人")))
                    { sawThreat = true; break; }
                }
            }
            // 更可靠的真实战斗信号：危险等级在心愿期间确实升到过 >=2（tick 边沿记录）。
            if (wishCombatFoughtTick > wishCreatedTick) sawThreat = true;
            if (!sawThreat) return false;
            int tick = Find.TickManager == null ? 0 : Find.TickManager.TicksGame;
            if (wishCombatStartTick < 0) wishCombatStartTick = tick;
            return tick - wishCombatStartTick >= 2 * GenDate.TicksPerHour;
        }

        private bool JudgeCelebration(Pawn companion, Pawn protagonist)
        {
            // 不再「有共同/送字样的记忆就算」——要求主角心情处于高位（>=0.75）且两人在场，
            // 才当"一起过了个像样的日子"。
            if (!companion.Spawned || !protagonist.Spawned || companion.Map != protagonist.Map) return false;
            if (companion.Position.DistanceTo(protagonist.Position) > 6f) return false;
            if (protagonist.needs != null && protagonist.needs.mood != null &&
                protagonist.needs.mood.CurLevel >= 0.75f)
                return true;
            return false;
        }

        // =========================================================
        // 7 类真实可检测心愿的判定（文档第六章 §2）
        // 每个判定都「防松」：真满足才算 true，不退回「有记忆就算」。
        // =========================================================

        // HaveThing：这件东西现在真在她身上（随身/装备/卧室）
        private bool JudgeHaveThing(Pawn companion)
        {
            if (string.IsNullOrEmpty(wishDefName)) return false;
            return PawnHasThing(companion, wishDefName);
        }

        // Eat：她「在心愿生成之后」真的吃到过目标食物。
        // 由 WishTickTracker 在每次她处于 Ingest 时记录 wishLastAteDef/Tick（真实 API：CurJob.def==Ingest + 目标 Thing.def）。
        private bool JudgeEat(Pawn companion, int tick)
        {
            if (string.IsNullOrEmpty(wishDefName)) return false;
            if (wishLastAteTick <= wishCreatedTick) return false; // 心愿生成前吃的不算
            return wishLastAteDef == wishDefName;
        }

        // RoomImpressive：她卧室印象分达到阈值（真实 API：Room.GetStat(RoomStatDefOf.Impressiveness)）
        private bool JudgeRoomImpressive(Pawn companion)
        {
            if (companion.ownership == null || companion.ownership.OwnedRoom == null) return false;
            float impress = 0f;
            try { impress = companion.ownership.OwnedRoom.GetStat(RoomStatDefOf.Impressiveness); }
            catch { return false; }
            return impress >= wishTargetFloat;
        }

        // DoTogether：两人在同一 Joy 活动上、距离近、且已持续一段时间（真实 API：双方 CurJob.def.joyKind + 距离）
        private bool JudgeDoTogether(Pawn companion, Pawn protagonist, int tick)
        {
            if (!companion.Spawned || !protagonist.Spawned || companion.Map != protagonist.Map) return false;
            if (companion.Position.DistanceTo(protagonist.Position) > 6f)
            {
                wishDoTogetherStartTick = -1;
                return false;
            }
            // 双方都在做 joy 类工作（joyKind 非空），或一方在做 joy 另一方就在旁边
            bool compJoy = companion.CurJob != null && companion.CurJob.def != null && companion.CurJob.def.joyKind != null;
            bool protJoy = protagonist.CurJob != null && protagonist.CurJob.def != null && protagonist.CurJob.def.joyKind != null;
            if (!compJoy && !protJoy)
            {
                wishDoTogetherStartTick = -1;
                return false;
            }
            // 也要她本人确实投入到 joy 里（不能只是站在旁边发呆）
            if (!compJoy)
            {
                wishDoTogetherStartTick = -1;
                return false;
            }
            if (wishDoTogetherStartTick < 0) wishDoTogetherStartTick = tick;
            // 一起持续够 1 游戏小时
            return tick - wishDoTogetherStartTick >= GenDate.TicksPerHour;
        }

        // Condition：对应天象正生效，且她在户外、清醒（真实 API：map.gameConditionManager.ActiveConditions + Position.Roofed + Downed/睡眠）
        private bool JudgeCondition(Pawn companion, int tick)
        {
            if (string.IsNullOrEmpty(wishDefName)) return false;
            Map map = companion != null ? companion.Map : Find.CurrentMap;
            if (map == null) return false;
            GameConditionDef want = DefDatabase<GameConditionDef>.GetNamedSilentFail(wishDefName);
            if (want == null) return false;
            bool active = false;
            try
            {
                if (map.gameConditionManager != null && map.gameConditionManager.ActiveConditions != null)
                {
                    for (int i = 0; i < map.gameConditionManager.ActiveConditions.Count; i++)
                    {
                        GameCondition gc = map.gameConditionManager.ActiveConditions[i];
                        if (gc != null && gc.def == want) { active = true; break; }
                    }
                }
            }
            catch { return false; }
            if (!active) return false;
            // 她必须户外且清醒清醒：不roofed、没躺下睡、没倒地
            if (!companion.Spawned || companion.Dead || companion.Downed) return false;
            if (companion.Position.Roofed(map)) return false;
            if (companion.CurJobDef == JobDefOf.LayDown) return false; // 睡觉中不算「看到」
            if (wishConditionSeenTick < 0) wishConditionSeenTick = tick;
            return true;
        }

        // Skill：她的该技能等级达到目标（真实 API：pawn.skills.GetSkill(SkillDef).Level）
        private bool JudgeSkill(Pawn companion)
        {
            if (string.IsNullOrEmpty(wishDefName)) return false;
            if (companion.skills == null) return false;
            SkillDef def = DefDatabase<SkillDef>.GetNamedSilentFail(wishDefName);
            if (def == null) return false;
            SkillRecord rec = companion.skills.GetSkill(def);
            if (rec == null) return false;
            return rec.Level >= wishTargetInt;
        }

        // Accompany：当天累计同处时长 ≥ 目标小时数（真实 API：每 30 tick 采样距离，累加）
        private bool JudgeAccompany(Pawn companion, Pawn protagonist, int tick)
        {
            int day = GenDate.DaysPassed;
            if (wishAccompanyDay != day)
            {
                // 跨游戏日则本次心愿周期内累加值仍保留（不做单日截断），但按当天口径记录
                wishAccompanyDay = day;
            }
            float targetTicks = wishTargetFloat * GenDate.TicksPerHour;
            return wishAccompanyAccumTicks >= (int)targetTicks;
        }

        // =========================================================
        // 高频采样（由主类 Tick 每 30 tick 调用）：喂给 Eat/Accompany 等需要事件/累积的判定
        // =========================================================
        private void WishTickTracker()
        {
            if (!wishActive || wishStatus != 0) return;
            if (Find.TickManager == null) return;
            int tick = Find.TickManager.TicksGame;
            Pawn companion = GetCompanion();
            Pawn protagonist = GetProtagonist();
            if (companion == null) return;

            // --- Eat 采样：她此刻正在 Ingest 且目标就是某种食物 → 记录 defName ---
            if (wishCategory == "eat" && companion.CurJob != null &&
                companion.CurJobDef == JobDefOf.Ingest)
            {
                Thing target = companion.CurJob.targetA.Thing;
                if (target != null && target.def != null && target.def.defName != null)
                {
                    wishLastAteTick = tick;
                    wishLastAteDef = target.def.defName;
                }
            }

            // --- Accompany 采样：两人同图、距离 ≤ 8 且都清醒、都在营地 → 累计 ---
            if (wishCategory == "accompany" && protagonist != null &&
                companion.Spawned && protagonist.Spawned && companion.Map == protagonist.Map &&
                !companion.Downed && !protagonist.Downed)
            {
                if (companion.Position.DistanceTo(protagonist.Position) <= 8f)
                {
                    if (wishAccompanyDay != GenDate.DaysPassed)
                    {
                        wishAccompanyDay = GenDate.DaysPassed;
                    }
                    wishAccompanyAccumTicks += 30; // 与调用间隔一致的 tick 增
                }
            }
        }

        // =========================================================
        // 小工具：轻量心愿台词（供 AutoWhimCheck 里可选地“随口提一句”）
        // =========================================================
        private string CurrentWishLine()
        {
            if (!wishActive || string.IsNullOrEmpty(wishDesc)) return null;
            return "（心里惦记着）" + wishDesc + "……";
        }

        private void LogWishError()
        {
            lock (wishLock)
            {
                if (!string.IsNullOrEmpty(wishPickError))
                {
                    Log.Warning("[RimCompanion] wish: " + wishPickError);
                    wishPickError = null;
                }
            }
        }
    }
}
