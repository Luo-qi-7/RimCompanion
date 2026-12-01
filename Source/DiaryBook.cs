using RimWorld;
using Verse;

namespace RimCompanion
{
    // 日记书自定义数据：承载"这本书对应哪一篇日记 / 最新全量文本 / 作者"。
    // 书本身的 title/body 由 DiaryBook.GenerateBook() 从这里读出来写进 Book 的私有字段。
    public class CompProperties_DiaryBook : CompProperties
    {
        public CompProperties_DiaryBook()
        {
            compClass = typeof(CompDiaryBook);
        }
    }

    public class CompDiaryBook : ThingComp
    {
        // 这本书当前承载的日记正文（= GetDiaryText 的快照）。
        public string diaryText = "";
        // 最近一次写入的季度序号，用于"原地更新而非重复生成"。
        public int quadrum = -1;
        // 作者短名（用于标题 "XX的日记"）。
        public string authorName = "";
        // 是否已经同步过（首帧 Spawn 时若为空则从 data 回填）。
        public bool hasText;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref diaryText, "diaryText", "");
            Scribe_Values.Look(ref quadrum, "quadrum", -1);
            Scribe_Values.Look(ref authorName, "authorName", "");
            Scribe_Values.Look(ref hasText, "hasText", false);
        }

        // 每次地图生成/读档后，确保书的标题与正文跟 comp 数据一致。
        public void ApplyToBook()
        {
            DiaryBook book = parent as DiaryBook;
            if (book == null) return;
            if (!hasText) return;
            book.SetDiaryContent(BuildTitle(authorName), diaryText);
        }

        private static string BuildTitle(string author)
        {
            if (string.IsNullOrEmpty(author)) return "日记";
            return author + "的日记";
        }
    }
}
