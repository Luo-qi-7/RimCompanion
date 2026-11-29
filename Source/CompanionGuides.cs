using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RimWorld;
using Verse;

namespace RimCompanion
{
    public partial class GameComponent_Companion
    {
        private static string GuideDirectory
        {
            get
            {
                string assembly = typeof(RimCompanionMod).Assembly.Location;
                string modRoot = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(assembly)));
                return Path.Combine(modRoot, "Guides", "Tasks");
            }
        }

        public static List<string> GetGuideNames()
        {
            List<string> names = new List<string>();
            try
            {
                if (!Directory.Exists(GuideDirectory)) return names;
                foreach (string path in Directory.GetFiles(GuideDirectory, "*.txt", SearchOption.AllDirectories))
                    names.Add(Path.GetFileNameWithoutExtension(path));
                names.Sort(StringComparer.CurrentCulture);
            }
            catch (Exception ex)
            {
                Log.Warning("[RimCompanion] guide list failed: " + ex.Message);
            }
            return names;
        }

        public bool ReadGuide(string guideName, out string text)
        {
            text = "";
            try
            {
                if (!Directory.Exists(GuideDirectory)) { text = "攻略目录不存在。"; return false; }
                string path = Directory.GetFiles(GuideDirectory, "*.txt", SearchOption.AllDirectories)
                    .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p).IndexOf(guideName, StringComparison.CurrentCultureIgnoreCase) >= 0);
                if (path == null) { text = "找不到攻略：" + guideName; return false; }
                text = File.ReadAllText(path);
                if (text.Length > 1800) text = text.Substring(0, 1800) + "\n……（后面还有内容）";
                return true;
            }
            catch (Exception ex)
            {
                text = "读取攻略失败：" + ex.Message;
                return false;
            }
        }

        public string GuideProgressText()
        {
            List<string> all = GetGuideNames();
            int done = completedGuides == null ? 0 : completedGuides.Count;
            string current = string.IsNullOrEmpty(activeGuide) ? "未开始" : activeGuide;
            return "攻略进度：已完成 " + done + "/" + all.Count + "，当前：" + current + "。";
        }

        public bool StartNextGuide(out string message)
        {
            message = "";
            if (completedGuides == null) completedGuides = new List<string>();
            List<string> all = GetGuideNames();
            foreach (string name in all)
            {
                if (completedGuides.Contains(name)) continue;
                if (name == activeGuide) { message = "当前攻略：" + name; return false; }
                activeGuide = name;
                AddMemory("开始攻略：" + name);
                message = "开始攻略：" + name + "。";
                return true;
            }
            message = "所有攻略都已完成。";
            return false;
        }

        public bool CompleteActiveGuide(out string message)
        {
            message = "";
            if (string.IsNullOrEmpty(activeGuide))
            {
                message = "当前没有进行中的攻略。";
                return false;
            }
            if (completedGuides == null) completedGuides = new List<string>();
            if (!completedGuides.Contains(activeGuide)) completedGuides.Add(activeGuide);
            AddMemory("攻略完成：" + activeGuide);
            message = "攻略「" + activeGuide + "」已完成。";
            activeGuide = "";
            return true;
        }

        public bool ExecuteGuideTool(BrainAction a, Pawn pawn)
        {
            if (a == null || pawn == null) return false;
            if (a.tool == "guide_progress")
            {
                string progress = GuideProgressText();
                ShowBubble(pawn, progress);
                AddChat("系统：" + progress);
                return true;
            }
            if (a.tool == "guide_start")
            {
                string startMessage;
                StartNextGuide(out startMessage);
                ShowBubble(pawn, startMessage);
                AddChat("系统：" + startMessage);
                return true;
            }
            if (a.tool == "guide_next")
            {
                string doneMessage;
                CompleteActiveGuide(out doneMessage);
                ShowBubble(pawn, doneMessage);
                AddChat("系统：" + doneMessage);
                return true;
            }
            if (a.tool == "guide_list")
            {
                string list = "可用攻略：" + string.Join("、", GetGuideNames().ToArray());
                ShowBubble(pawn, list);
                AddChat("系统：" + list);
                return true;
            }
            if (a.tool == "guide_read")
            {
                string text;
                if (ReadGuide(a.target, out text))
                {
                    ShowBubble(pawn, "我看到了攻略：" + a.target);
                    AddChat("系统：" + text);
                }
                else
                {
                    ShowBubble(pawn, text);
                    AddChat("系统：" + text);
                }
                return true;
            }
            if (a.tool == "quest_list")
            {
                List<string> quests = new List<string>();
                if (Find.QuestManager != null && Find.QuestManager.QuestsListForReading != null)
                {
                    foreach (Quest quest in Find.QuestManager.QuestsListForReading)
                    {
                        if (quest == null) continue;
                        quests.Add(quest.name + "（" + quest.State + "）");
                    }
                }
                string text = quests.Count == 0 ? "现在没有可查看的任务。" : "任务：" + string.Join("；", quests.ToArray());
                ShowBubble(pawn, text);
                AddChat("系统：" + text);
                return true;
            }
            if (a.tool == "quest_detail")
            {
                Quest found = null;
                if (Find.QuestManager != null && Find.QuestManager.QuestsListForReading != null)
                {
                    foreach (Quest quest in Find.QuestManager.QuestsListForReading)
                    {
                        if (quest != null && (string.IsNullOrEmpty(a.target) || quest.name.IndexOf(a.target, StringComparison.CurrentCultureIgnoreCase) >= 0))
                        {
                            found = quest;
                            break;
                        }
                    }
                }
                string text = found == null ? "找不到任务：" + (a.target ?? "") : found.name + "\n" + found.description + "\n状态：" + found.State;
                ShowBubble(pawn, found == null ? text : "找到了任务：" + found.name);
                AddChat("系统：" + text);
                return true;
            }
            if (a.tool == "guide_done")
            {
                string name = string.IsNullOrEmpty(a.target) ? "当前攻略" : a.target;
                AddMemory("攻略完成：" + name);
                ShowBubble(pawn, "攻略「" + name + "」我记下了。");
                AddChat("系统：攻略「" + name + "」已完成并记入长期记录。");
                return true;
            }
            if (a.tool == "preset_done")
            {
                string name = string.IsNullOrEmpty(a.target) ? "当前房间" : a.target;
                AddMemory("房间完成：" + name);
                ShowBubble(pawn, "房间「" + name + "」建好了，我记下了。");
                return true;
            }
            if (a.tool == "preset_retry")
            {
                string message;
                if (!PlanPresetRoom(a.preset ?? a.target, out message) && !string.IsNullOrEmpty(message))
                {
                    ShowBubble(pawn, message);
                    AddChat("系统：" + message);
                }
                return true;
            }
            return false;
        }
    }
}
