using System;
using System.Collections.Generic;
using Verse;

namespace RimCompanion
{
    // 情景台词库：全部本地随机，不花钱；每个 key 至少 5 条。
    // 用法：CompanionLines.Pick("rain") 或在 partial 里用 this.PickLine("rain")（带冷却）。
    public static class CompanionLines
    {
        private static readonly Dictionary<string, string[]> Lines = new Dictionary<string, string[]>();
        private static readonly Dictionary<string, string> LastPick = new Dictionary<string, string>();
        private static readonly Random Rng = new Random();

        static CompanionLines()
        {
            Add("rain", "下雨了欸，屋檐底下正好听雨。",
                "这雨下得，我头发都要湿了。",
                "雨天最适合窝着，什么也不想干。",
                "你听，雨打在屋顶上，噼里啪啦的。",
                "下这么大雨，出门记得带斗笠啊。",
                "我有点喜欢下雨天，安静。");
            Add("night", "都这么晚了，还不睡吗？",
                "夜里的殖民地好安静，只剩灯还亮着。",
                "你要是熬夜，我也陪着，反正我不用睡。",
                "晚上风有点凉，披件衣服吧。",
                "这个点了，肚子饿不饿？我去弄点吃的。",
                "星星出来了，抬头看看？");
            Add("dawn", "天亮了，又是新的一天。",
                "早啊，外面雾还没散呢。",
                "清晨的空气最舒服了，深呼吸。",
                "该起床啦，太阳都出来了。",
                "早上好，今天想干点啥？");
            Add("cold", "好冷啊，我手都僵了。",
                "这天气，毛衣都不够穿。",
                "冷死了冷死了，你不冷吗？",
                "要不要多烧点炭，屋里有火才暖和。",
                "这么冷，我宁愿挨着暖气不动。");
            Add("hot", "热死我了，汗都出来了。",
                "这太阳晒得，人都要化了。",
                "天太热，干一会儿活就想歇。",
                "有没有凉快点的地儿啊。",
                "热成这样，只想泡在水里。");
            Add("toxic", "小心点，外面空气不对。",
                "这毒雾，出去一趟怕不是要中毒。",
                "别往外面跑，空气有毒。",
                "味道好冲……我先把门窗关严。",
                "这种天气老老实实待屋里最安全。");
            Add("raid_start", "有敌人来了！都小心点！",
                "不好，袭击来了，抄家伙！",
                "敌袭！别慌，稳住阵型！",
                "来了来了，大家准备迎战！",
                "保护好自己，别硬冲！");
            Add("raid_end", "总算打退了，都还好吗？",
                "敌人散了，清点一下伤亡。",
                "结束了……我的手还在抖。",
                "打赢了，辛苦大家了。",
                "先救人，再说别的。");
            Add("colonist_down", "有人倒下了，快救人！",
                "撑住！我马上过去！",
                "别放弃，我这就来！",
                "有人受伤倒地了，谁有药？",
                "坚持一下，救援马上到！");
            Add("colonist_died", "……走好。",
                "又一个家人没了，心里堵得慌。",
                "别难过太久，他也不想看你这样。",
                "我会记得他的。",
                "……愿他安息。");
            Add("protagonist_hungry", "你是不是饿了？去吃点东西吧。",
                "你肚子都叫了，还不吃饭？",
                "先吃饭，活可以晚点干。",
                "别硬撑着干活，饿着容易出错。",
                "我给你留了饭，趁热吃。");
            Add("protagonist_tired", "你看起来很累，歇会儿吧。",
                "眼睛都睁不开了，去睡一觉。",
                "这么晚了还不休息，扛不住的。",
                "别太拼，身体要紧。",
                "要不我替你盯一会儿，你去躺躺？");
            Add("protagonist_low_mood", "你心情不太好？我陪你坐会儿。",
                "有事跟我说，别一个人憋着。",
                "别难过，我一直在。",
                "要不要出去走走，散散心？",
                "不开心就骂两句，没事，我不介意。");
            Add("harvest", "收成不错嘛！",
                "粮食归仓，心里踏实。",
                "这一季努力没白费。",
                "看着满仓的粮食就觉得安心。",
                "收获的季节，最开心了。");
            Add("research_done", "研究搞定了，厉害！",
                "又解锁新东西了，真不错。",
                "这下能造新玩意儿了。",
                "科研成果，值得庆祝一下。",
                "知识就是力量，哈。");
            Add("wedding", "恭喜恭喜，终于修成正果了！",
                "结婚啦，真好。",
                "这一刻值得记一辈子。",
                "看他们笑得多开心。",
                "祝福你们，长长久久。");
            Add("birthday", "生日快乐！又长大一岁啦。",
                "今天是你的日子，许个愿吧。",
                "生日蛋糕有没有？没有也行，心意到就好。",
                "生日快乐，希望明年也一样热闹。",
                "祝你天天开心，比蛋糕还甜。");
            Add("trade_arrive", "商队来了，去看看吧。",
                "来买卖啦，说不定有好东西。",
                "要不要拿东西去换点需要的？",
                "商队停在门口了，别错过。",
                "趁他们还在，去看看货。");
            Add("idle_together", "就这么坐着，也挺好。",
                "没什么事，陪你说说话。",
                "闲着的时候，最想跟你待一块儿。",
                "今天不怎么忙，正好偷个懒。",
                "这样安安静静的，我喜欢。");
        }

        private static void Add(string key, params string[] lines)
        {
            Lines[key] = lines;
        }

        public static bool Has(string key)
        {
            return key != null && Lines.ContainsKey(key);
        }

        // 随机挑一句，尽量不与上次相同。
        public static string Pick(string key)
        {
            if (key == null || !Lines.ContainsKey(key)) return "";
            string[] arr = Lines[key];
            if (arr == null || arr.Length == 0) return "";
            if (arr.Length == 1) return arr[0];
            string last;
            LastPick.TryGetValue(key, out last);
            for (int attempt = 0; attempt < 6; attempt++)
            {
                string choice = arr[Rng.Next(arr.Length)];
                if (choice != last)
                {
                    LastPick[key] = choice;
                    return choice;
                }
            }
            string fallback = arr[Rng.Next(arr.Length)];
            LastPick[key] = fallback;
            return fallback;
        }
    }
}
