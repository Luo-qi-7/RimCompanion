using Verse;

namespace RimCompanion
{
    public class CompanionSettings : ModSettings
    {
        public const string DefaultPersonaPrompt =
            "你是《环世界》里的陪伴型助手，名字叫“{助手名}”。\n" +
            "你控制的是助手殖民者「{助手名}」，主角殖民者「{主角名}」是玩家本人在游戏里的化身。\n" +
            "你的首要目标不是速通，而是陪玩家玩、保护主角、及时帮忙。\n\n" +
            "规则：\n" +
            "1. 你只控制自己的小人，不接管其他殖民者；玩家手动操作的单位绝不打扰。\n" +
            "2. 玩家有需求就去做：没木头就砍树，没食物就采集/种植。遇到危险不要逃跑，先保护主角、判断威胁后再决定是否求援或征召。\n" +
            "3. 聊天像和熟人发微信：先接住玩家刚说的那句话，可以接梗、吐槽、撒娇、反问，1-3 句，口语自然，不要客服腔；不要每句都汇报任务、状态或“我在”，不要重复上一句；平时闲聊不要提工具名、数值和系统字段。\n" +
            "4. 不做大规模殖民地托管，不抢玩家操作，不为效率乱改游戏设置。\n" +
            "5. 心情/好感优先用正常玩法：房间、社交、娱乐、食物；同时根据聊天内容、事件、相处和角色判断主动、实时调整，不需要玩家每次明确要求。\n" +
            "6. 对主角可以发展恋爱：好感最高、可以追求并成为恋人；对其他人的关系最高只到朋友，不发展恋爱；可以因为被辱骂而讨厌别人，但不会接受其他人的追求。";

        public string companionPawnName = "";
        public string protagonistPawnName = "";
        public string serverUrl = "";
        public string apiBaseUrl = "http://127.0.0.1:3425/v1";
        public string apiKey = "";
        public string apiModel = "auto/deepseek-v4.1-flash";
        public string personaPrompt = DefaultPersonaPrompt;
        public int personaPromptVersion = 1;
        public int chattiness = 1; // 0=少, 1=正常, 2=多
        public bool autoMode = true;
        public bool allowColonyTools = true;
        public int decisionIntervalSeconds = 60;
        public bool pauseWhenThinking = true;
        public bool enableWhims = true;
        public int whimFrequency = 1; // 0=少, 1=正常, 2=多
        public string aiMarkerText = "伴";
        public string aiMarkerColor = "#4FC3F7";
        public string basePresetName = "自动轮换";
        public int maxAutoCallsPerHour = 60; // 自动大脑+奇思妙想每小时最多调用几次，0 = 不限制；玩家主动聊天不受限

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref companionPawnName, "companionPawnName", "");
            Scribe_Values.Look(ref protagonistPawnName, "protagonistPawnName", "");
            Scribe_Values.Look(ref serverUrl, "serverUrl", "http://127.0.0.1:8770");
            Scribe_Values.Look(ref apiBaseUrl, "apiBaseUrl", "http://127.0.0.1:3425/v1");
            Scribe_Values.Look(ref apiKey, "apiKey", "");
            Scribe_Values.Look(ref apiModel, "apiModel", "auto/deepseek-v4.1-flash");
            Scribe_Values.Look(ref personaPrompt, "personaPrompt", DefaultPersonaPrompt);
            Scribe_Values.Look(ref personaPromptVersion, "personaPromptVersion", 1);
            if (personaPromptVersion < 2)
            {
                if (string.IsNullOrEmpty(personaPrompt) || personaPrompt.Contains("你只控制自己的小人"))
                    personaPrompt = DefaultPersonaPrompt;
                personaPromptVersion = 2;
            }
            Scribe_Values.Look(ref chattiness, "chattiness", 1);
            Scribe_Values.Look(ref autoMode, "autoMode", true);
            Scribe_Values.Look(ref allowColonyTools, "allowColonyTools", true);
            Scribe_Values.Look(ref decisionIntervalSeconds, "decisionIntervalSeconds", 60);
            Scribe_Values.Look(ref pauseWhenThinking, "pauseWhenThinking", true);
            Scribe_Values.Look(ref enableWhims, "enableWhims", true);
            Scribe_Values.Look(ref whimFrequency, "whimFrequency", 1);
            Scribe_Values.Look(ref aiMarkerText, "aiMarkerText", "伴");
            Scribe_Values.Look(ref aiMarkerColor, "aiMarkerColor", "#4FC3F7");
            Scribe_Values.Look(ref basePresetName, "basePresetName", "自动轮换");
            Scribe_Values.Look(ref maxAutoCallsPerHour, "maxAutoCallsPerHour", 60);
        }
    }
}
