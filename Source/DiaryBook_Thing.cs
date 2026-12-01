using System.Collections.Generic;
using RimWorld;
using Verse;

namespace RimCompanion
{
    // 日记书物品类：继承原版 Book，接管标题/正文写入。
    // 原版 Book.title 与 descriptionFlavor 为 private，无公开 setter，
    // 因此这里通过反射（ Harmony 未依赖，用 .NET 反射最小侵入）写入这两个私有字段。
    // GenerateBook() 是 original 的 public virtual，我们 override 它：
    //  - 不跑 Grammar（避免随机书名/简介覆盖我们的日记内容）；
    //  - 从 CompDiaryBook 读取正文写入 Book 私有字段。
    public class DiaryBook : Book
    {
        private static readonly System.Reflection.FieldInfo _titleField =
            typeof(Book).GetField("title", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private static readonly System.Reflection.FieldInfo _flavorField =
            typeof(Book).GetField("descriptionFlavor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private static readonly System.Reflection.FieldInfo _descField =
            typeof(Book).GetField("description", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        // 直接写 Book 的私有标题/正文/flavor 字段。
        public void SetDiaryContent(string title, string body)
        {
            string safeTitle = string.IsNullOrEmpty(title) ? "日记" : title;
            string safeBody = body ?? "";
            if (_titleField != null) _titleField.SetValue(this, safeTitle);
            if (_flavorField != null) _flavorField.SetValue(this, safeBody);
            // description 缓存清空，让 DescriptionDetailed getter 重新生成（它会拼 title+flavor）。
            if (_descField != null) _descField.SetValue(this, null);
        }

        public override void GenerateBook(Pawn author = null, long? fixedDate = null)
        {
            // 完全跳过 Grammar 生成，仅从 comp 数据写入。
            CompDiaryBook comp = this.TryGetComp<CompDiaryBook>();
            if (comp != null && comp.hasText)
            {
                string t = string.IsNullOrEmpty(comp.authorName) ? "日记" : comp.authorName + "的日记";
                SetDiaryContent(t, comp.diaryText);
            }
            else
            {
                SetDiaryContent("日记", "（这一页还空着。）");
            }
        }

        // 存档读回后（title 已随 Book.ExposeData 恢复），确保 comp->书内容一致；
        // 同时兜底：若 title 为空（例如旧存档里没有该字段），从 comp 回填。
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            CompDiaryBook comp = this.TryGetComp<CompDiaryBook>();
            if (comp != null && comp.hasText)
            {
                comp.ApplyToBook();
            }
        }
    }
}
