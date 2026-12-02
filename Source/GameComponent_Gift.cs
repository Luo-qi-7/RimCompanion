using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimCompanion
{
    // 亲手做礼物：好感达到阈值且有工坊/材料时，她每隔一段时间做一件礼物送给主角。
    // 全部作为 GameComponent_Companion 的 partial 扩展。
    // 线程安全范式照抄 Correspondence：异步回调只入队，主线程 Tick 里 Flush 落地生成 Thing。
    public partial class GameComponent_Companion
    {
        // ===================== 持久化状态 =====================
        // 上次送礼的 GenDate.DaysPassed，-1 表示还没送过。
        private int lastGiftDay = -1;
        // 累计送礼次数（存档跟踪用）。
        private int giftGivenCount = 0;
        // 最近一次礼物的物品标签，给面板/日志看。
        private string lastGiftLabel = "";

        // 送礼门槛与频率
        private const float GiftMinAffection = 50f;     // 好感低于这个不做礼物
        private const int GiftCooldownDaysLow = 7;      // 好感 50~70：每 7 天
        private const int GiftCooldownDaysHigh = 5;     // 好感 >=70：每 5 天
        private const float GiftHighAffection = 70f;

        private void ExposeGift()
        {
            Scribe_Values.Look(ref lastGiftDay, "lastGiftDay", -1);
            Scribe_Values.Look(ref giftGivenCount, "giftGivenCount", 0);
            Scribe_Values.Look(ref lastGiftLabel, "lastGiftLabel", "");
        }

        // ===================== 主线程队列（异步结果落地） =====================
        private readonly object giftLock = new object();
        // 待落地礼物：文本 + 当时的 tick。
        private readonly List<GiftRequest> pendingGifts = new List<GiftRequest>();

        private class GiftRequest
        {
            public string line;     // 她送礼时说的一句话（模型或兜底）
            public int tick;
            public GiftRequest(string line, int tick) { this.line = line; this.tick = tick; }
        }

        private void EnqueueGift(string line, int tick)
        {
            lock (giftLock) { pendingGifts.Add(new GiftRequest(line, tick)); }
        }

        // 每 tick 由主类调用（错开 %N），在主线程落地：生成 Thing、赠予主角、冒泡。
        private void FlushGiftQueues()
        {
            List<GiftRequest> batch = null;
            lock (giftLock)
            {
                if (pendingGifts.Count > 0)
                {
                    batch = new List<GiftRequest>(pendingGifts);
                    pendingGifts.Clear();
                }
            }
            if (batch == null) return;
            for (int i = 0; i < batch.Count; i++)
            {
                try { LandGift(batch[i]); }
                catch (Exception e) { Log.Warning("[RimCompanion] LandGift failed: " + e.Message); }
            }
        }

        // ===================== 调度：每日检查是否该做礼物 =====================
        // %60000≈每日调度一次（实际挂在 %N 上，见主类 Tick）。
        private void AutoHandmadeGiftCheck()
        {
            if (Current.Game == null || Find.TickManager == null) return;
            Pawn companion = GetCompanion();
            Pawn protagonist = GetProtagonist();
            if (companion == null || protagonist == null) return;
            if (companion.Dead || protagonist.Dead) return;
            if (!companion.Spawned || !IsAIControlled(companion)) return;

            float aff = GetAffection(companion);
            if (aff < GiftMinAffection) return;   // 好感不够，不做

            int today = GenDate.DaysPassed;
            int cooldown = aff >= GiftHighAffection ? GiftCooldownDaysHigh : GiftCooldownDaysLow;
            if (lastGiftDay >= 0 && today - lastGiftDay < cooldown) return; // 冷却中

            // 需要有材料/工坊可用；没有就跳过这轮（不报错、不写冷却，下次再试）。
            if (!HasCraftingMaterials(companion)) return;

            lastGiftDay = today;   // 占住冷却，避免同一天反复触发
            StartCraftGift(companion, protagonist, aff);
        }

        // 判断是否有材料（用库存里任意可堆叠的原材料近似；没有就不做）。
        // 找不到就返回 false，本轮跳过。
        private bool HasCraftingMaterials(Pawn companion)
        {
            if (companion.inventory != null && companion.inventory.innerContainer != null
                && companion.inventory.innerContainer.Count > 0)
                return true;
            Map map = companion.Map;
            if (map == null) return false;
            // 地图上至少有木头或钢铁一类基础材料即视为可取材。
            try
            {
                if (map.listerThings.ThingsOfDef(ThingDefOf.WoodLog).Count > 0) return true;
                ThingDef steel = DefDatabase<ThingDef>.GetNamedSilentFail("Steel");
                if (steel != null && map.listerThings.ThingsOfDef(steel).Count > 0) return true;
            }
            catch { }
            return false;
        }

        // ===================== 发起（可选择走模型生成一句台词） =====================
        private void StartCraftGift(Pawn companion, Pawn protagonist, float aff)
        {
            int tick = Find.TickManager.TicksGame;

            // 纯本地兜底台词；autoMode 关闭时直接用，不花钱。
            string localLine = LocalGiftLine(aff);
            bool tryModel = RimCompanionMod.Settings != null && RimCompanionMod.Settings.autoMode;
            if (!tryModel)
            {
                EnqueueGift(localLine, tick);
                return;
            }

            string recent = BuildRecentMemorySnippet(3);
            string prompt = "[做礼物任务] 你（" + companion.LabelShort + "）亲手做了一件小礼物准备送给" +
                protagonist.LabelShort + "。请只用一句 15~40 字的话，说明你把礼物塞给他时说了什么，带点你平时的口吻，" +
                "不要引号、不要解释、不要旁白。当前好感约 " + Mathf.RoundToInt(aff) + "/100。" +
                (string.IsNullOrEmpty(recent) ? "" : "\n最近发生的事：\n" + recent);

            try
            {
                CompanionBrain.AskAsync(prompt, delegate (string content)
                {
                    string line = CleanModelText(content);
                    if (string.IsNullOrEmpty(line)) line = localLine;
                    EnqueueGift(line, tick);
                },
                delegate (string err) { EnqueueGift(localLine, tick); }, false, true, false);
            }
            catch
            {
                EnqueueGift(localLine, tick);
            }
        }

        // ===================== 主线程落地：生成礼物并赠送 =====================
        private void LandGift(GiftRequest req)
        {
            if (Current.Game == null) return;
            Pawn companion = GetCompanion();
            Pawn protagonist = GetProtagonist();
            if (companion == null || protagonist == null) return;
            if (companion.Map == null || protagonist.Map == null) return;
            if (companion.Map != protagonist.Map) return;   // 不在同一张地图就不落地，跳过本轮

            float aff = GetAffection(companion);
            Thing gift = MakeGiftThing(aff, companion.Map);
            if (gift == null) return;   // 生成失败（缺 Def 等），跳过，不报错

            // 掉在主角身边：优先塞进主角背包，塞不进就掉在他脚下。
            bool given = false;
            try
            {
                if (protagonist.inventory != null && protagonist.inventory.innerContainer != null
                    && protagonist.inventory.innerContainer.TryAdd(gift, false))
                    given = true;
            }
            catch { }
            if (!given)
            {
                IntVec3 cell = CellFinder.RandomClosewalkCellNear(protagonist.Position, protagonist.Map, 3);
                if (!cell.IsValid) cell = protagonist.Position;
                GenSpawn.Spawn(gift, cell, protagonist.Map);
            }

            lastGiftLabel = gift.LabelCap;
            giftGivenCount++;

            // 她说一句话（冒泡 + 进聊天）。
            string line = req.line;
            if (string.IsNullOrEmpty(line)) line = LocalGiftLine(aff);
            ShowBubble(companion, line);
            AddChat(companion.LabelShort + "：" + line);

            // 礼物效果：主角加一点好心情；好感也小涨一点（她花心思他也领情）。
            AddMoodMemoryForHours(protagonist, 4f, 12f, "收到" + companion.LabelShort + "亲手做的礼物");
            AddAffection(companion, 1.5f);

            AddEvent("亲手做了一件礼物（" + gift.LabelCap + "）送给主角。", 3);
        }

        // 生成礼物物品：好感越高越精致。
        // 优先用可制作的、符合场景的 ThingDef；找不到高价值的就退回基础手工艺品/食物。
        private Thing MakeGiftThing(float aff, Map map)
        {
            ThingDef def = PickGiftDef(aff);
            if (def == null)
            {
                Log.Warning("[RimCompanion] gift: no suitable ThingDef found");
                return null;
            }
            Thing thing = ThingMaker.MakeThing(def, null);
            if (thing == null) return null;

            // 精致度：高好感给更好的材质/更高品质（能做 quality 的才有意义，这里尽力而为）。
            try
            {
                CompQuality cq = thing.TryGetComp<CompQuality>();
                if (cq != null)
                {
                    QualityCategory q = aff >= 90f ? QualityCategory.Masterwork
                        : aff >= GiftHighAffection ? QualityCategory.Excellent
                        : QualityCategory.Good;
                    cq.SetQuality(q, ArtGenerationContext.Colony);
                }
            }
            catch { }
            return thing;
        }

        // 按好感挑选礼物 Def（优先手工艺品/装饰雕塑，退回精致/普通食物）。
        // 全部用 GetNamedSilentFail，缺 Def 时逐级回退，绝不抛异常。
        private ThingDef PickGiftDef(float aff)
        {
            if (aff >= GiftHighAffection)
            {
                // 高好感：小型雕塑（有品质、有市场价值，符合「亲手做的精致礼物」）。
                string[] highPool = { "SculptureSmall", "StatueSmall", "SculptureGrand" };
                for (int i = 0; i < highPool.Length; i++)
                {
                    ThingDef d = DefDatabase<ThingDef>.GetNamedSilentFail(highPool[i]);
                    if (d != null && d.category == ThingCategory.Building) return d;
                }
            }
            // 中/低好感，或上面都没命中：食物（精致→普通）。
            string[] foodPool = { "MealFine", "MealSimple", "Pemmican" };
            for (int i = 0; i < foodPool.Length; i++)
            {
                ThingDef d = DefDatabase<ThingDef>.GetNamedSilentFail(foodPool[i]);
                if (d != null) return d;
            }
            // 极端兜底：任意有市场价值的可搬物品（取第一个可用者）。
            foreach (ThingDef d in DefDatabase<ThingDef>.AllDefs)
            {
                if (d == null) continue;
                if (d.category != ThingCategory.Item) continue;
                if (d.BaseMarketValue <= 0f) continue;
                if (d.mineable) continue;
                return d;
            }
            return null;
        }

        // ===================== 兜底台词池 =====================
        private static readonly string[] GiftLinesHigh = new string[]
        {
            "喏，我自己做的，别嫌弃啊……不许说不好看。",
            "做了好几天，手都磨红了，就为了塞给你。",
            "给你做的，比别人的都好，你可得好好收着。",
            "试试？不合心意我也不会再做一个啦。",
        };

        private static readonly string[] GiftLinesLow = new string[]
        {
            "闲着做的，顺手给你，别嫌土。",
            "喏，做了个小的，爱要不要。",
            "今天有空，鼓捣了个东西给你。",
            "拿着吧，反正放着也是放着。",
        };

        private string LocalGiftLine(float aff)
        {
            string[] pool = aff >= GiftHighAffection ? GiftLinesHigh : GiftLinesLow;
            return pool[Rand.Range(0, pool.Length)];
        }
    }
}
