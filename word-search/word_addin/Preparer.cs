// הכנת המסמכים לחיפוש מאחורי הקלעים – לפי ההנחיות של Microsoft לתוספים:
//   * כל גישה למודל של Word רק מהתהליך הראשי (המודל הוא STA), ומעט ככל האפשר;
//   * עבודה כבדה (חלוקה, טביעת אצבע, בניית מפת החיפוש) – על תהליך נפרד / ברכיב העזר, בעדיפות נמוכה;
//   * שום דבר בזמן הפתיחה עצמה: הטקסט נקרא (קריאה אחת) רגע אחרי שהמסמך נפתח, בהפסקה קצרה בהקלדה.
//
// מהירות בלי לתקוע: ההכנה לא מחכה שהמשתמש יפסיק לעבוד. היא רצה כל הזמן, במנות קצרות מאוד:
//   * כל קריאה ל-Word קצרה (קריאת רמת החלוקה של פסקה אחת), ובכל מנה כמה שנכנס בזמן שלה – ולכן המסך
//     וההקלדה לא מרגישים אותה;
//   * היא עוצרת רק בזמן כתיבה (הקשה במקלדת ב-Word או בחלונית – Typing). תזוזת עכבר וגלילה לא עוצרות
//     אותה, רק מקצרות את המנות כדי שהמסך יישאר חלק. כמה עבודה בכל מנה: אחרי הקשה – ~12 אלפיות שנייה,
//     כשלא מקלידים כמה שניות – יותר. בין המנות Word מטפל בכל מה שמחכה לו;
//   * לא מחכים לרכיב העזר: בזמן שהוא בונה את מפת החיפוש (בתהליך אחר), הכותרות כבר נקראות.
//
// כותרות בלי Word: במסמך docx שמור, רמות הכותרות נקראות ישירות מהקובץ ברכיב העזר (כמו שחלונית הניווט
// של Word קוראת אותן – תכונה של הפסקה, לא חיפוש). רק מה שלא התאים נבדק ב-Word.
//
// תמיד מוכן, בלי להפעיל את החלונית: התוסף עוקב ברקע אחרי כל מסמך פתוח (Watch, פעם בחצי שנייה, בלי
// קריאות ל-Word כשאין מה לעשות). אחרי עריכה – כשלא מקלידים 8 שניות (או מיד כשעוברים לחלונית החיפוש) –
// המסמך נקרא שוב ולרכיב העזר נשלחים רק השינויים; אם הסמן היה בפסקאות שאולי הפכו לכותרות – נבדקות רק הן. בזמן הקלדה – כלום.
// ההמתנה ארוכה יותר במסמך שקריאתו לוקחת יותר זמן, כך שגם במסמך ענק Word לא מרגיש את זה.
//
// לא עושים פעמיים את אותה עבודה:
//   * לכל מסמך נשמר בדיסק (HeadingCache) מה שנקרא ממנו. בפתיחה הבאה, אם הקובץ לא השתנה – הכותרות
//     מוכנות מיד; אם השתנה – הרמות עוברות לפסקאות שלא השתנו, נבדקות רק הפסקאות החדשות, וברקע נעשה
//     אימות מלא אחד (שינוי של סגנון בלבד לא נראה בטקסט);
//   * מפת החיפוש עצמה נשמרת בדיסק אצל רכיב העזר לפי טביעת האצבע של הטקסט – לא נשלחת ולא נבנית שוב
//     (נשמרת כשהמסמך נסגר; מסמך שלא נפתח 3 ימים – נמחק, ונבנה שוב כשייפתח);
//   * אחרי עריכה בודקים רק את הפסקאות שנוספו או שנערכו, ולרכיב העזר נשלחות רק הן (patch) – המילים של
//     שאר הפסקאות לא מעובדות שוב.
//   * פסקה שהפכה לכותרת (או הפסיקה להיות כותרת) בלי שהטקסט שלה השתנה – כלומר החלת סגנון – זה תמיד קורה
//     במקום שבו נמצא הסמן. לכן נרשמים המקומות שבהם הסמן היה (Touched), ובחיפוש הבא נבדקות רק הפסקאות
//     שם – כמה עשרות לכל היותר, בלי מעבר על כל המסמך. רק אם באמת נוספה, הוסרה או השתנתה כותרת – רמות
//     הכותרות מתעדכנות והתוצאות של חיפוש בכותרות מתרעננות.
//
// כותרת = פסקה עם רמת חלוקה 1–9, כמו בחלונית הניווט של Word (סגנונות "כותרת 1–9" וגם סגנונות אישיים).
// הכותרות נקראות במעבר על הפסקאות של המסמך (Paragraph.OutlineLevel, ולכותרת – גם הטקסט והמקום), ולא
// בחיפוש של Word: ההגדרות של Find משותפות לחיפוש של Word עצמו (חלונית הניווט, "חיפוש והחלפה"), וכל חיפוש
// כזה ברקע איפס את החיפוש שהמשתמש עשה ב-Word. שום פעולה ברקע לא משתמשת ב-Find, לא משנה את המסמך ולא
// מזיזה את הסמן.
//
// בחיפוש קוראים את הטקסט מחדש רק אם ייתכן שהמסמך השתנה מאז הקריאה הקודמת: האורך השתנה,
// המסמך נשמר, או שהסמן זז במסמך שיש בו שינויים שלא נשמרו (כל הקלדה מזיזה את הסמן).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Word = Microsoft.Office.Interop.Word;
using Timer = System.Windows.Forms.Timer;

namespace HebDocSearch.WordAddin
{
    internal sealed class Preparer : IDisposable
    {
        internal sealed class DocState
        {
            public Word.Document Doc;
            public string Path;                 // המקום של המסמך (לשמירה בדיסק); null למסמך חדש בלי שם
            public DocText Text;                // הגרסה האחרונה שנקראה
            public string IndexedKey;           // הגרסה שרכיב העזר כבר בנה לה מפת חיפוש
            public bool NeedsRead = true;
            public bool NeedsHeadings;          // הרמות חסרות (לא נקראו, או שיש פסקאות חדשות לבדוק)
            public bool NeedsVerify;            // הרמות ידועות, אבל רוצים אימות מלא ברקע
            public bool Unverified;             // ייתכן שסגנון של פסקה השתנה מאז הקריאה המלאה האחרונה
            public int Edits;                   // כמה פעמים המסמך נקרא מחדש (כדי לדעת אם סריקה שהסתיימה עדיין תקפה)
            public DateTime LastFullScan;
            public bool Reading, Indexing;
            public bool DocxPending;            // רמות הכותרות נקראות עכשיו מקובץ ה-docx (בלי Word)
            public DateTime DocxSince;
            public double IndexProgress;        // 0..1 – בניית מפת החיפוש ברכיב העזר
            public double HeadingProgress;      // 0..1 – קריאת הכותרות (לא יורד)
            public DateTime NotBefore;
            public HeadingScan Scan;
            public string Error, HeadingsError;

            // מה היה כשקראנו את הטקסט – כדי לדעת אם צריך לקרוא שוב
            public int ReadEnd = -1;
            public bool ReadSaved;
            public bool SelChanged, SaveEvent;
            public int ReadEditKeys;            // מונה ההקשות (Typing.EditKeys) כשקראנו
            public int KeysSeen;                // מונה ההקשות כשהסמן זז במסמך הזה – הקשות שהגיעו אליו (ולא למסמך אחר)
            public DateTime LastWatch;
            public readonly List<int[]> Touched = new List<int[]>();   // מקומות שבהם הסמן היה (אולי הוחל שם סגנון)
            public bool TouchOnly;              // NeedsHeadings רק בשביל בדיקת המקומות האלה (המסמך מוכן לחיפוש)
            public bool FileCheck;              // הרמות שנשמרו נבדקות עכשיו מול קובץ ה-docx (בלי Word)
            public Dictionary<string, object> FileReply;   // תשובת הקובץ שמחכה לסוף בדיקת הפסקאות שהשתנו
            public string FileReplyText;        // הטקסט שהיה במסמך כשהקובץ נקרא (אם נערך מאז – הקובץ כבר לא המסמך)
            public string PersistedKey;         // הגרסה האחרונה שרכיב העזר שמר בדיסק
            public DateTime LastRead;
            public long LastReadMs;
            public TextRead Read;               // קריאה שקטה של הטקסט שעוד לא הסתיימה (במנות קצרות)
            public bool Urgent;                 // המשתמש מחכה לקריאה הזו (חיפוש מהחלונית) – לא מחכים להפסקה בהקלדה
            public int QuietFailures;           // הקריאה השקטה נכשלה שוב ושוב במסמך הזה – חוזרים לקריאה אחת

            // עדכון נקודתי: אחרי הקלדה קוראים רק את הפסקאות שסביב המקומות שבהם הסמן היה, לא את כל המסמך
            public RawText Raw;                 // הטקסט כפי שנקרא בפעם האחרונה
            public bool SelKnown;               // הבחירה האחרונה שראינו במסמך
            public int SelStory;                // איפה היא: 0 גוף המסמך, 1 הערות שוליים / סיום, 2 מקום אחר (כותרת עליונה, תיבת טקסט…)
            public int SelUndoKeys;             // Typing.UndoKeys באותו רגע
            public int SelStart, SelEnd, SelKeys, SelDocEnd;   // איפה היא הייתה, מונה ההקשות ואורך המסמך באותו רגע
            public long EditLo = long.MaxValue, EditHi = -1;   // התחום שבו הוקלד מאז הקריאה האחרונה
            public long EditSlack;              // כמה המקומות האלה עלולים לזוז (הקלדה במקום אחר לפניהם)
            public int EditCount;               // בכמה מקומות נערך (מקום אחד – אין מה שיזיז אותו)
            public int WatchEnd = -1;           // אורך המסמך בבדיקה האחרונה, ומתי הוא השתנה – כדי לעדכן רק
            public DateTime ChangedAt;          // כשהמסמך "נרגע" (הדבקה גדולה, כמה פעולות עכבר ברצף)
            // מה שלא מתעדכן נקודתית לא נקרא בזמן העבודה: המסמך נקרא כולו (במנות שקטות) רק כשהמשתמש נח חצי דקה,
            // או כשהוא עובר לחיפוש בחלונית.
            public bool MainStale;              // גוף המסמך השתנה במקום לא ידוע (חיפוש והחלפה, עדכון נקודתי שלא הצליח)
            public bool NotesStale;             // הוקלד בהערות השוליים / הסיום
            public int ReadDialogKeys;          // Typing.DialogKeys בקריאה האחרונה
            public int LocalUpdates;            // כמה עדכונים נקודתיים היו מאז הקריאה המלאה האחרונה
            public bool FullCheck;              // הקריאה הבאה – מלאה (אימות שקט של העדכונים הנקודתיים)
            public int Confirmed;               // כמה אימותים ברצף אישרו את העדכונים הנקודתיים
            public bool LocalOff;               // אימות גילה שעדכון נקודתי החמיץ שינוי – במסמך הזה קוראים רק הכל
            public DateTime LastFull;           // מתי המסמך נקרא כולו בפעם האחרונה
        }

        /// <summary>קריאה של טקסט המסמך במנות קצרות – כדי ש-Word לא ייעצר אף פעם ליותר מכמה אלפיות שנייה.</summary>
        internal sealed class TextRead
        {
            public int Keys, End0;              // מונה ההקשות ואורך המסמך כשהתחלנו – אם השתנו, מתחילים מחדש
            public bool Saved0;
            public int Phase;                   // 0 גוף המסמך, 1 הערות שוליים, 2 הערות סיום, 3–4 מקומות ההפניות, 5 סוף
            public int Pos, StoryEnd;
            public int Chunk = 20000;           // כמה תווים בקריאה אחת (מתכוונן לפי הזמן שהיא לוקחת)
            public readonly System.Text.StringBuilder Main = new System.Text.StringBuilder(),
                                                      Foot = new System.Text.StringBuilder(),
                                                      End = new System.Text.StringBuilder();
            public string Raw;
            public DocNotes Notes;
            public System.Collections.IEnumerator Iter;
            public int RefIndex, Failures;
            public readonly Stopwatch Work = new Stopwatch();
            public readonly Stopwatch Since = Stopwatch.StartNew();
            public int Slices, Chunks;
            public long Longest;
            public bool Verify;                 // המסמך לא נערך מאז העדכון הנקודתי האחרון – הקריאה הזו מאמתת אותו
        }

        internal sealed class HeadingScan
        {
            public DocText Text;
            public int[] Levels;
            public bool Verify;                 // אימות ברקע של רמות שכבר ידועות
            public int Phase;                   // 0 מעבר על כל הפסקאות, 3 רק הפסקאות שהשתנו מאז הגרסה הקודמת
            public Word.Paragraph Para;         // שלב 0: הפסקה הבאה לבדיקה (null בהתחלה / אחרי תקלה)
            public bool Started;
            public int Resume;                  // אחרי תקלה (למשל הפסקה נמחקה) – ממשיכים מהמקום הזה
            public int Visited;                 // כמה פסקאות כבר נבדקו
            public int OutlineIndex;
            public int[] Changed;               // שלב 3: הפסקאות לבדיקה
            public List<int[]> Touch;           // שלב 3: וגם הפסקאות במקומות שבהם הסמן היה
            public int TouchIndex, TouchChecked, TouchChanged;
            public int Checked, Missed;
            public int Found, Unmatched, Failures;
            public int EditsAtStart;
            public bool Failed;
            public Stopwatch Time = new Stopwatch();
        }

        const int IncrementalLimit = 500;       // יותר פסקאות שהשתנו (למשל הדבקה גדולה) – קוראים את כל הכותרות
        const int TickMs = 30;
        const int WatchMs = 500;                // כשאין עבודה: בדיקה אם מסמך נערך (בלי קריאות ל-Word)
        const int MaxFailures = 6;              // כישלונות רצופים (Word עסוק) לפני שמוותרים

        readonly ThisAddIn _addin;
        readonly HelperClient _helper;
        readonly System.Windows.Forms.Control _ui;       // להחזרת תוצאות מהתהליך הנפרד לתהליך הראשי
        readonly Timer _timer = new Timer { Interval = TickMs };
        readonly List<DocState> _docs = new List<DocState>();
        readonly HashSet<string> _sent = new HashSet<string>();
        readonly List<Task> _saving = new List<Task>();      // שמירות לדיסק שעוד רצות (מחכים להן כש-Word נסגר)
        readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        readonly DateTime _started = DateTime.Now;
        bool _openDocsQueued;
        int _ignoreSelectionUntil;
        IntPtr _mainWindow;
        int _mainWindowAt;

        /// <summary>האימות ברקע גילה שרמות הכותרות השתנו (למשל פסקה שהפכה לכותרת בלי שהטקסט שלה השתנה).</summary>
        public event Action<Word.Document> HeadingsChanged;
        /// <summary>גרסה חדשה של המסמך (טקסט או כותרות) מוכנה לחיפוש ברכיב העזר – החלונית מרעננת בשקט את
        /// התוצאות המוצגות, כדי שהרשימה תמיד תתאים למסמך. בלי שום קריאה ל-Word.</summary>
        public event Action<Word.Document> TextIndexed;

        /// <summary>הגרסה האחרונה של המסמך, אם רכיב העזר כבר מוכן לחפש בה; אחרת null.</summary>
        public DocText IndexedText(Word.Document doc)
        {
            var s = Find(doc);
            return s != null && s.Text != null && !s.Reading && s.IndexedKey == s.Text.Key ? s.Text : null;
        }

        public Preparer(ThisAddIn addin, HelperClient helper)
        {
            _addin = addin;
            _helper = helper;
            _ui = new System.Windows.Forms.Control();
            IntPtr unused = _ui.Handle;          // יוצר את החלון הנסתר בתהליך הראשי
            Typing.Start();
            FocusGuard.Start();
            Background(HeadingCache.Cleanup);    // מה שנשמר על מסמכים שלא נפתחו 3 ימים
            _timer.Tick += (s, e) => Tick();
            _timer.Start();
        }

        // ================================================================ מצב המסמכים
        DocState Find(Word.Document doc)
        {
            foreach (var s in _docs)
                if (ReferenceEquals(s.Doc, doc)) return s;
            return null;
        }

        DocState StateOf(Word.Document doc)
        {
            var s = Find(doc);
            if (s == null)
            {
                s = new DocState { Doc = doc, NotBefore = DateTime.Now };
                _docs.Add(s);
            }
            return s;
        }

        /// <summary>מסמך נפתח: רק רושמים אותו. ההכנה תתחיל רגע אחרי שהפתיחה הסתיימה.</summary>
        public void Enqueue(Word.Document doc, int delayMs)
        {
            bool isNew = Find(doc) == null;
            var s = StateOf(doc);
            DateTime when = DateTime.Now.AddMilliseconds(delayMs);
            if (isNew || when < s.NotBefore) s.NotBefore = when;
            _timer.Start();
        }

        public void Forget(Word.Document doc)
        {
            var s = Find(doc);
            if (s == null) return;
            _docs.Remove(s);
            Persist(s, false);
        }

        /// <summary>המסמך נסגר: מה שנבנה בשבילו נשמר בדיסק, כדי שבפתיחה הבאה לא ייבנה שוב. (בדרך כלל כבר
        /// נשמר – השמירה נעשית אחרי כל עדכון, ולא מחכה לסגירה: בסגירת Word אין תמיד זמן.)</summary>
        void Persist(DocState s, bool wait)
        {
            try { SaveCache(s); } catch (Exception e) { Log.Error("save cache", e); }
            DocText dt = s.Text;
            string key = null;
            lock (_sent)
            {
                if (dt != null && _sent.Contains(dt.Key)) key = dt.Key;
                else if (s.IndexedKey != null && _sent.Contains(s.IndexedKey)) key = s.IndexedKey;
            }
            if (key != null) PersistKey(s, key, wait);
        }

        /// <summary>מבקש מרכיב העזר לשמור בדיסק את הגרסה הזו של המסמך. זול: גרסה ערוכה נשמרת כקובץ קטן של
        /// השינויים בלבד. כך גם אם Word נסגר בבת אחת, בפתיחה הבאה נשלח רק מה שהשתנה.</summary>
        void PersistKey(DocState s, string key, bool wait)
        {
            if (key == null || s.Path == null || s.PersistedKey == key) return;
            s.PersistedKey = key;
            string id = IdOf(s);
            Action work = () =>
            {
                try
                {
                    var reply = Call(new Dictionary<string, object> { ["cmd"] = "persist", ["doc"] = key, ["id"] = id }, true, null, 15000);
                    bool ok = Ok(reply);
                    if (!ok) Post(() => { if (s.PersistedKey == key) s.PersistedKey = null; });
                    Log.Write($"persist {key}: " + (!ok ? "failed"
                        : !(reply.ContainsKey("saved") && reply["saved"] is bool b && b) ? "already on disk"
                        : reply.ContainsKey("patch") ? "saved (only the changes)" : "saved"));
                }
                catch (Exception e) { Log.Write("persist failed: " + e.Message); }
            };
            if (wait) work();
            else Track(Background(work));
        }

        /// <summary>מזהה קבוע של המסמך (לפי המקום שלו), כדי שרכיב העזר יזהה גרסה קודמת של אותו מסמך.</summary>
        static string IdOf(DocState s)
        {
            string path = s.Path;
            return path == null ? null : DocText.Fnv64(path.ToLowerInvariant()).ToString("x16");
        }

        void Track(Task task)
        {
            lock (_saving)
            {
                _saving.RemoveAll(t => t.IsCompleted);
                _saving.Add(task);
            }
        }

        public string Status(Word.Document doc)
        {
            var s = Find(doc);
            if (s == null || (s.Text == null && !s.Reading))
                return "המסמך יוכן לחיפוש בעוד רגע. אפשר כבר לחפש.";
            if (s.Error != null) return "אפשר לחפש. (ההכנה ברקע נכשלה: " + s.Error + ")";
            if (s.Text == null || s.Reading || s.Indexing && s.IndexedKey == null)
                return "מכין את המסמך לחיפוש…";
            int percent = Percent(s);
            if (percent < 100) return $"מכין את המסמך לחיפוש… {percent}%";
            string counts = Words.Paragraphs(s.Text.MainCount) + (s.Text.NoteCount > 0 ? " · " + Words.Notes(s.Text.NoteCount) : "");
            return "המסמך מוכן לחיפוש · " + counts + " · " + Words.Headings(s.Text.Headings);
        }

        /// <summary>כמה מההכנה הסתיים: קריאת הטקסט (5%), מפת החיפוש ברכיב העזר (60%), הכותרות (35%).
        /// 100 רק כשהכל מוכן – אפשר לחפש תוך כדי הקלדה, וגם בכותרות.</summary>
        static int Percent(DocState s)
        {
            if (s.Text == null || s.Reading) return 2;
            bool indexed = s.IndexedKey != null && s.IndexedKey.StartsWith(s.Text.TextHash + "/", StringComparison.Ordinal);
            bool headings = s.Text.HasLevels && (!s.NeedsHeadings || s.TouchOnly) && !s.DocxPending;
            if (indexed && headings) return 100;
            double index = indexed ? 1 : Math.Min(0.99, Math.Max(0, s.IndexProgress));
            double heads = headings ? 1 : Math.Min(0.99, s.Scan != null ? Math.Max(s.HeadingProgress, ScanProgress(s.Scan)) : s.HeadingProgress);
            if (!headings) s.HeadingProgress = heads;
            return (int)Math.Min(99, Math.Round(5 + 60 * index + 35 * heads));
        }

        static double ScanProgress(HeadingScan scan)
        {
            if (scan.Verify) return 1;
            if (scan.Phase == 0) return Math.Min(1, (double)scan.Visited / Math.Max(1, scan.Text.MainCount));
            return scan.Changed == null || scan.Changed.Length == 0 ? 1 : (double)scan.OutlineIndex / scan.Changed.Length;
        }

        // ================================================================ זיהוי שינויים (בלי לקרוא את המסמך)
        const int TouchedLimit = 64;            // מקומות שנשמרים (הישנים נשכחים)
        const int TouchParagraphs = 150;        // לכל היותר כמה פסקאות נבדקות בבדיקת המקומות

        /// <summary>הסמן זז באחד החלונות (כל הקלדה מזיזה אותו). נרשם רק המקום שלו בגוף המסמך (כמה קריאות
        /// קצרות) – כדי שבחיפוש הבא ייבדקו רק הפסקאות שם, אם הוחל בהן סגנון כותרת.</summary>
        /// <summary>הסמן זז בגוף המסמך (בלי שום קריאה נוספת ל-Word).</summary>
        public event Action<Word.Document> CursorMoved;
        bool _pausedForWordUi;

        /// <summary>איפה הסמן, ובאיזה מקום הוקלד מאז הבחירה הקודמת – כדי שאחרי הקלדה אפשר יהיה לקרוא רק את
        /// הסביבה של המקומות האלה. ההקלדה עצמה לא מדווחת; יודעים רק שבין שתי בחירות המונה של ההקשות עלה, ולכן
        /// מה שהוקלד נמצא ליד הבחירה הקודמת (עד מספר ההקשות והשינוי באורך המסמך לכל כיוון).</summary>
        void TrackCursor(Word.Selection sel)
        {
            DocState s = null;
            try
            {
                if (sel == null) return;
                s = Find(sel.Document);
                if (s == null) return;
                int keys = Typing.EditKeys;
                int docEnd = s.Doc.Content.End;
                if (!s.SelKnown && s.Text != null && keys != s.ReadEditKeys) s.MainStale = true;   // הוקלד לפני שידענו איפה
                NoteBurst(s, keys, docEnd);
                Word.WdStoryType story = sel.StoryType;
                int undo = Typing.UndoKeys;
                bool undone = s.SelKnown && undo != s.SelUndoKeys;
                s.SelStory = story == Word.WdStoryType.wdMainTextStory ? 0
                           : story == Word.WdStoryType.wdFootnotesStory || story == Word.WdStoryType.wdEndnotesStory ? 1 : 2;
                s.SelStart = sel.Start;
                s.SelEnd = sel.End;
                if (undone)
                {
                    // ביטול / חזרה: מה שהשתנה נמצא במקום שהסמן קפץ אליו – גם הוא נכנס לתחום שייקרא
                    long burst = Math.Abs((long)unchecked(keys - s.SelKeys));
                    long margin = burst + Math.Abs((long)docEnd - s.SelDocEnd);
                    if (s.SelStory == 0) AddEdit(s, s.SelStart, s.SelEnd, margin);
                    else if (s.SelStory == 1) s.NotesStale = true;
                }
                s.SelKeys = keys;
                s.SelUndoKeys = undo;
                s.SelDocEnd = docEnd;
                s.SelKnown = true;
            }
            catch
            {
                // לא ידוע איפה הסמן – המסמך ייקרא כולו (בשקט) כשהמשתמש ינוח
                if (s != null) { s.SelKnown = false; s.MainStale = s.NotesStale = true; }
                else foreach (var x in _docs) { x.SelKnown = false; x.MainStale = x.NotesStale = true; }
            }
        }

        static void AddEdit(DocState s, long start, long end, long margin)
        {
            s.EditCount++;
            s.EditLo = Math.Min(s.EditLo, Math.Max(0, start - margin));
            s.EditHi = Math.Max(s.EditHi, end + margin);
            s.EditSlack += margin + (end - start);
        }

        static void NoteBurst(DocState s, int keys, int docEnd)
        {
            // נערך ליד הבחירה הקודמת: הוקלד משהו, או שאורך המסמך השתנה (הדבקה / מחיקה בעכבר)
            if (!s.SelKnown || (keys == s.SelKeys && docEnd == s.SelDocEnd)) return;
            if (s.SelStory != 0)
            {
                // הוקלד בהערות השוליים / הסיום – הן יתעדכנו כשהמשתמש ינוח. במקום אחר (כותרת עליונה, תיבת טקסט,
                // הערת צד) – זה בכלל לא חלק מהטקסט שמחפשים בו.
                if (s.SelStory == 1 && keys != s.SelKeys) s.NotesStale = true;
                return;
            }
            long burst = Math.Abs((long)unchecked(keys - s.SelKeys));
            AddEdit(s, s.SelStart, s.SelEnd, burst + Math.Abs((long)docEnd - s.SelDocEnd));
        }

        /// <summary>הטקסט נקרא (בכל דרך): מכאן עוקבים מחדש אחרי מה שיוקלד.</summary>
        void ReadDone(DocState s, RawText raw, bool full)
        {
            s.Raw = raw;
            s.EditLo = long.MaxValue;
            s.EditHi = -1;
            s.EditSlack = 0;
            s.EditCount = 0;
            s.ReadDialogKeys = Typing.DialogKeys;
            if (full) { s.LocalUpdates = 0; s.FullCheck = false; s.LastFull = DateTime.Now; s.MainStale = s.NotesStale = false; }
            else s.LocalUpdates++;
        }

        public void OnSelectionChange(Word.Selection sel)
        {
            TrackCursor(sel);                                                             // תמיד – גם בבחירה שלנו
            if (unchecked(Environment.TickCount - _ignoreSelectionUntil) < 0) return;     // הבחירה שלנו
            foreach (var x in _docs) x.SelChanged = true;
            try
            {
                if (sel == null || sel.StoryType != Word.WdStoryType.wdMainTextStory) return;
                var s = Find(sel.Document);
                if (s == null) return;
                try { CursorMoved?.Invoke(s.Doc); }                  // רשימת הכותרות מסמנת את הכותרת שהסמן תחתיה
                catch (Exception e) { Log.Error("cursor moved", e); }
                // הסמן זז כי Word קפץ לתוצאה של החיפוש שלו (המיקוד בחלונית הניווט) – זו לא עריכה ולא מקום לבדוק
                // (תיבת דו-שיח כמו "חיפוש והחלפה" כן יכולה לערוך – שם ממשיכים)
                if (FocusGuard.InWordUi && !FocusGuard.InDialog) return;
                s.KeysSeen = Typing.EditKeys;                       // הקשות שהגיעו למסמך הזה
                int a = sel.Start, b = sel.End;
                var list = s.Touched;
                if (list.Count > 0)
                {
                    int[] last = list[list.Count - 1];
                    if (a <= last[1] + 2 && b >= last[0] - 2)          // אותו מקום (הקלדה, סימון מורחב) – מרחיבים
                    {
                        last[0] = Math.Min(last[0], a);
                        last[1] = Math.Max(last[1], b);
                        return;
                    }
                }
                list.Add(new[] { a, b });
                if (list.Count > TouchedLimit) list.RemoveAt(0);
            }
            catch { }
        }

        /// <summary>יש מקומות שבהם הסמן היה מאז הבדיקה האחרונה – בודקים אותם (בלי לקרוא את כל הכותרות).</summary>
        void CheckTouched(DocState s)
        {
            if (s.Touched.Count == 0 || s.Text == null || !s.Text.HasLevels || s.NeedsHeadings || s.Scan != null) return;
            s.NeedsHeadings = true;
            s.TouchOnly = true;
            Wake(s, 0);
        }

        public void OnBeforeSave(Word.Document doc)
        {
            var s = Find(doc);
            if (s != null) s.SaveEvent = true;
        }

        /// <summary>בחירה של תוצאה במסמך (לא נחשבת עריכה של המשתמש).</summary>
        public void SelectInDocument(Action select)
        {
            _ignoreSelectionUntil = unchecked(Environment.TickCount + 400);
            try { select(); }
            finally { _ignoreSelectionUntil = unchecked(Environment.TickCount + 300); }
        }

        static bool AutoSaveOn(Word.Document doc)
        {
            try { return (bool)((dynamic)doc).AutoSaveOn; }     // Word 2016 ואילך
            catch { return false; }
        }

        /// <summary>האם הטקסט שכבר נקרא עדיין נכון (כמה קריאות זולות ל-Word, בלי לקרוא את הטקסט).</summary>
        bool Fresh(DocState s)
        {
            if (s.Text == null || s.ReadEnd < 0) return false;
            if (s.MainStale || s.NotesStale) return false;        // יש שינוי שעוד לא נקרא (מחכה שהמשתמש ינוח)
            if (Typing.Active)
            {
                // נערך רק אם הוקלד משהו במסמך, האורך השתנה, או שמסמך שהיה שמור כבר לא שמור (עריכה בעכבר:
                // הדבקה, גרירה, תפריט). לחיצה בעכבר, גלילה או מעבר בין התוצאות – לא קוראים שוב.
                if (KeysPending(s)) return false;
                if (s.Doc.Content.End != s.ReadEnd) return false;
                return !(s.ReadSaved && !s.Doc.Saved);
            }
            if (s.SaveEvent) return false;
            if (s.Doc.Content.End != s.ReadEnd) return false;
            if (!s.SelChanged) return true;
            // הסמן זז: אם המסמך היה שמור כשקראנו ועדיין שמור (ואין שמירה אוטומטית) – לא נערך
            return s.ReadSaved && s.Doc.Saved && !AutoSaveOn(s.Doc);
        }

        /// <summary>המשתמש עבר לשדה החיפוש. בזמן הכתיבה במסמך התוסף לא עושה כלום; רק עכשיו, אם הוקלד משהו
        /// במסמך מאז הקריאה האחרונה, קוראים אותו שוב (קריאה אחת) ושולחים לרכיב העזר רק את הפסקאות שהשתנו –
        /// כך שעד שהמשתמש מסיים להקליד את מילות החיפוש, הכל כבר מעודכן.</summary>
        /// <summary>הוקלד משהו במסמך הזה מאז שנקרא (הקשות במסמך אחר לא נחשבות).</summary>
        static bool KeysPending(DocState s) => unchecked(s.KeysSeen - s.ReadEditKeys) > 0;

        public void Poke(Word.Document doc)
        {
            var s = Find(doc);
            if (s == null || s.Text == null || s.Reading || !Typing.Active) return;
            if (!KeysPending(s) && !s.MainStale && !s.NotesStale) return;
            // המשתמש עבר לשדה החיפוש: מעדכנים עכשיו – נקודתית, או (אם יש שינוי שחיכה) קריאה של כל המסמך במנות
            // קצרות בין ההקשות, בלי לעצור את Word ואת ההקלדה בשדה החיפוש
            s.NeedsRead = true;
            s.Urgent = true;
            Wake(s, 0);
        }

        /// <summary>לפני חיפוש מהחלונית: אם המסמך השתנה מאז שנקרא (או עוד לא נקרא) – הוא נקרא עכשיו בשקט, במנות
        /// קצרות, ו-true אומר "נסו שוב בעוד רגע". false – הטקסט מעודכן ואפשר לחפש מיד, בלי לעצור את Word.</summary>
        public bool UpdatingQuietly(Word.Document doc)
        {
            var s = Find(doc);
            if (s == null) return false;
            if (s.Reading) return true;                          // הטקסט נקרא, והגרסה החדשה נבנית עכשיו
            try
            {
                if (s.Read == null && FocusGuard.Run(() => Fresh(s))) return false;
            }
            catch { return false; }
            s.NeedsRead = true;
            s.Urgent = true;
            Wake(s, 0);
            return true;
        }

        public bool WillRead(Word.Document doc)
        {
            var s = Find(doc);
            try { return s == null || !FocusGuard.Run(() => Fresh(s)); }
            catch { return true; }
        }

        /// <summary>האם אפשר לחפש תוך כדי הקלדה: המסמך כבר נקרא, לא השתנה, ורכיב העזר כבר בנה את מפת החיפוש
        /// (וגם הכותרות, לחיפוש בכותרות). אחרת חיפוש תוך כדי הקלדה היה קורא את המסמך ומעכב את Word.</summary>
        public bool ReadyForLive(Word.Document doc, bool headings)
        {
            var s = Find(doc);
            if (s == null || s.Text == null || s.Reading || s.Indexing || s.IndexedKey != s.Text.Key) return false;
            if (headings && (!s.Text.HasLevels || s.NeedsHeadings)) return false;
            try { return FocusGuard.Run(() => Fresh(s)); }
            catch { return false; }
        }

        /// <summary>הטקסט של המסמך כפי שנקרא: גוף המסמך, והערות השוליים והסיום.</summary>
        internal sealed class RawText
        {
            public string Main;
            public DocNotes Notes;
            string _hash;
            public string Hash => _hash ?? (_hash = DocText.Hash(Main, Notes));      // מחושב פעם אחת
        }

        RawText ReadText(DocState s)
        {
            var sw = Stopwatch.StartNew();
            s.Read = null;                             // קריאה שקטה שהתחילה – מיותרת
            s.ReadEditKeys = Typing.EditKeys;
            s.KeysSeen = s.ReadEditKeys;
            string raw = s.Doc.Content.Text;           // קריאה אחת של כל גוף המסמך
            DocNotes notes = ReadNotes(s.Doc, raw);    // ועוד קריאה אחת לכל סוג הערות (אם יש)
            s.ReadEnd = s.Doc.Content.End;
            s.ReadSaved = s.Doc.Saved;
            s.SelChanged = false;
            s.SaveEvent = false;
            s.LastRead = DateTime.Now;
            s.LastReadMs = sw.ElapsedMilliseconds;
            Log.Write($"read {raw.Length:N0} chars" +
                      (notes.Empty ? "" : $" + {notes.FootCount:N0} footnotes ({notes.Footnotes.Length:N0} chars), {notes.EndCount:N0} endnotes ({notes.Endnotes.Length:N0} chars)" +
                                          (notes.FootRefs == null && notes.EndRefs == null ? ", reference places unknown" : "")) +
                      $" in {sw.ElapsedMilliseconds}ms");
            var result = new RawText { Main = raw, Notes = notes };
            ReadDone(s, result, true);
            return result;
        }

        /// <summary>הערות השוליים והסיום: הטקסט של כל סוג בקריאה אחת (StoryRanges), ומקום סימן ההפניה של כל
        /// הערה – מהתו ‎\u0002‎ בטקסט הגוף כשיש רק סוג אחד של הערות (בלי שום קריאה נוספת), אחרת מ-Word.</summary>
        static DocNotes ReadNotes(Word.Document doc, string raw)
        {
            var n = new DocNotes();
            try
            {
                n.FootCount = doc.Footnotes.Count;
                n.EndCount = doc.Endnotes.Count;
                if (n.FootCount == 0 && n.EndCount == 0) return n;
                if (n.FootCount > 0) n.Footnotes = doc.StoryRanges[Word.WdStoryType.wdFootnotesStory].Text ?? "";
                if (n.EndCount > 0) n.Endnotes = doc.StoryRanges[Word.WdStoryType.wdEndnotesStory].Text ?? "";
                var marks = new List<int>();
                for (int i = 0; i < raw.Length; i++) if (raw[i] == '\u0002') marks.Add(i);
                if (n.EndCount == 0 && marks.Count == n.FootCount) { n.FootRefs = marks.ToArray(); n.RefsAreRaw = true; }
                else if (n.FootCount == 0 && marks.Count == n.EndCount) { n.EndRefs = marks.ToArray(); n.RefsAreRaw = true; }
                else if (n.FootCount + n.EndCount <= 3000)
                {
                    // שני הסוגים יחד (או סימנים מיוחדים): המקום של כל הפניה מ-Word – קריאה קצרה לכל הערה
                    // (מעבר אחד על האוסף – לא Footnotes[i], שב-Word מתחיל כל פעם מההתחלה)
                    n.FootRefs = new int[n.FootCount];
                    int k = 0;
                    foreach (Word.Footnote f in doc.Footnotes) { if (k < n.FootCount) n.FootRefs[k] = f.Reference.Start; k++; }
                    if (k != n.FootCount) throw new COMException("footnotes changed while reading");
                    n.EndRefs = new int[n.EndCount];
                    k = 0;
                    foreach (Word.Endnote e in doc.Endnotes) { if (k < n.EndCount) n.EndRefs[k] = e.Reference.Start; k++; }
                    if (k != n.EndCount) throw new COMException("endnotes changed while reading");
                }
            }
            catch (COMException e)
            {
                Log.Write("notes: " + e.Message);
                n.FootRefs = n.EndRefs = null;
            }
            return n;
        }

        /// <summary>המסמך נקרא מחדש כי ייתכן שהשתנה. (סגנון כותרת שהוחל בלי שינוי טקסט נבדק במקומות שבהם הסמן
        /// היה – CheckTouched – ולכן אין צורך לקרוא שוב את כל הכותרות, לא עכשיו ולא בפתיחה הבאה.)</summary>
        static void Reread(DocState s)
        {
            s.Edits++;
        }

        // ================================================================ הלולאה: מנות קצרות, כל הזמן
        void Tick()
        {
            try
            {
                if (!_openDocsQueued)
                {
                    if ((DateTime.Now - _started).TotalSeconds < 3 || IdleMs() < 300) return;
                    _openDocsQueued = true;
                    QueueOpenDocuments();
                }

                // המשתמש בחלק אחר של Word (למשל מחפש בחלונית הניווט): לא נוגעים במסמך עד שהוא חוזר לטקסט
                // או לחלונית שלנו – אחרת החיפוש של Word מתאפס
                bool wordUi = FocusGuard.InWordUi;
                if (wordUi != _pausedForWordUi)
                {
                    _pausedForWordUi = wordUi;
                    Log.Write(wordUi ? $"paused: focus is in another part of Word ({FocusGuard.FocusClass})" : "resumed: focus is back");
                }
                if (wordUi) { _timer.Interval = WatchMs; return; }

                // קודם מה שחסר (טקסט, ואז כותרות), ורק אחר כך אימות
                DocState next = null;
                int nextRank = int.MaxValue;
                bool pending = false;
                DateTime now = DateTime.Now;
                foreach (var s in _docs)
                {
                    if (s.Reading) continue;                    // התוצאה תגיע לבד, ותפעיל את השעון אם צריך
                    if (s.DocxPending)
                    {
                        // הכותרות נקראות מהקובץ ברכיב העזר; אם זה נתקע – חוזרים לקריאה דרך Word
                        if ((now - s.DocxSince).TotalSeconds < 20) { pending = true; continue; }
                        s.DocxPending = false;
                        Log.Write("headings from file: no answer in time – reading them in Word");
                    }
                    int rank = s.NeedsRead ? 0 : s.NeedsHeadings ? 1 : s.NeedsVerify ? 2 : -1;
                    if (rank < 0) continue;
                    pending = true;
                    if (s.NotBefore <= now && rank < nextRank) { next = s; nextRank = rank; }
                }
                if (!pending)
                {
                    _timer.Interval = WatchMs;                 // אין עבודה – רק מעקב, לאט
                    Watch();
                    return;
                }
                _timer.Interval = TickMs;
                if (next == null) return;

                if (next.NeedsRead)
                {
                    // קריאת הטקסט – במנות קצרות (כמה אלפיות שנייה כל אחת), כדי ש-Word לא ייעצר. מתחילים בהפסקה
                    // קצרה בהקלדה; הקלדה במסמך באמצע הקריאה מבטלת אותה (מתחילים שוב כשההקלדה נעצרת)
                    int budget = Math.Min(SliceBudget(), ReadSliceMs);
                    if (next.Urgent) budget = FocusGuard.MouseDown ? 0 : ReadSliceMs;     // המשתמש מחכה לתוצאות
                    else if (next.Read == null && TypingIdleMs() < 350) budget = 0;
                    if (budget > 0 && WordAvailable())
                    {
                        var clock = Stopwatch.StartNew();
                        FocusGuard.Run(() => BeginRead(next, budget));
                        Slow("reading the text", clock, budget);
                    }
                }
                else
                {
                    int budget = SliceBudget();
                    if (budget > 0 && WordAvailable())
                    {
                        var clock = Stopwatch.StartNew();
                        FocusGuard.Run(() => HeadingSlice(next, budget));
                        Slow("checking headings", clock, budget);
                    }
                }
            }
            catch (COMException e)
            {
                // Word עסוק (למשל חלון דו-שיח או עריכה בתא) – מנסים שוב בעוד רגע
                Log.Write("busy: " + e.Message);
                foreach (var s in _docs) if (s.NotBefore < DateTime.Now.AddSeconds(2)) s.NotBefore = DateTime.Now.AddSeconds(2);
            }
            catch (Exception e)
            {
                Log.Error("tick", e);
                foreach (var s in _docs) if (s.NotBefore < DateTime.Now.AddSeconds(5)) s.NotBefore = DateTime.Now.AddSeconds(5);
            }
        }

        /// <summary>מנה ברקע שעצרה את Word ליותר ממה שתוכנן – נרשמת ביומן, כדי שאפשר יהיה לדעת מה תקע.</summary>
        static void Slow(string what, Stopwatch clock, int budgetMs)
        {
            long ms = clock.ElapsedMilliseconds;
            if (ms >= 150 && ms > budgetMs * 2) Log.Write($"slow: {what} held Word for {ms}ms (planned {budgetMs}ms)");
        }

        /// <summary>כמה אלפיות שנייה של עבודה מול Word מותר עכשיו. רק כתיבה עוצרת: מיד אחרי הקשה – כלום (Word
        /// מטפל בה); אחר כך מנה קצרה שלא מורגשת; כשלא מקלידים כמה שניות – מנות ארוכות יותר. עכבר לא עוצר:
        /// בזמן תזוזה, גלילה או גרירה המנות רק קצרות (כדי שהמסך יישאר חלק).</summary>
        static int SliceBudget()
        {
            int typing = TypingIdleMs();
            if (typing < 100) return 0;
            int budget = typing < 1000 ? 12 : typing < 5000 ? 30 : 50;
            // לחיצה / סימון / גרירה בעכבר (ורגע אחריהם): לא נוגעים במסמך – זה מפריע לסימון ולהזזת הסמן
            if (FocusGuard.MouseBusy()) return 0;
            if (IdleMs() < 400) return Math.Min(budget, 16);          // העכבר זז / גלילה
            return budget;
        }

        /// <summary>זמן מההקשה האחרונה (ואם אין "וו" למקלדת – מכל קלט, כמו קודם).</summary>
        static int TypingIdleMs() => Typing.Active ? Typing.IdleMs : IdleMs();


        void QueueOpenDocuments()
        {
            int n = 0;
            foreach (Word.Document d in _addin.Application.Documents)
            {
                Enqueue(d, 0);
                if (++n >= 20) break;
            }
        }

        // ================================================================ קריאת הטקסט
        const string Transient = "typing during the update";
        const int LocalLimit = 400000;          // עדכון נקודתי – עד תחום כזה (במקומות במסמך); מעבר לזה קריאה מלאה

        RawText TryLocal(DocState s)
        {
            if (s.Text == null || s.MainStale) return null;
            if (s.Raw != null && s.Text.TextHash != s.Raw.Hash) return null;   // הטקסט השמור אינו הגרסה שבזיכרון (נבנית עכשיו)
            // חיפוש והחלפה (הקלדה בתיבת דו-שיח), מקום לא ידוע, או מסמך שעדכון נקודתי כבר החמיץ בו שינוי:
            // אין עדכון נקודתי – המסמך ייקרא כולו כשהמשתמש ינוח
            if (s.Raw == null || !s.SelKnown || s.LocalOff || Typing.DialogKeys != s.ReadDialogKeys)
            {
                s.MainStale = true;
                return null;
            }
            var sw = Stopwatch.StartNew();
            try
            {
                string why;
                RawText raw = ReadLocal(s, out why);
                if (raw == null)
                {
                    if (why != Transient) s.MainStale = true;
                    Log.Write($"local update not possible ({why}) – the whole document will be read when you pause, or before a search");
                }
                else Slow("local update", sw, 60);
                return raw;
            }
            catch (Exception e)
            {
                s.MainStale = true;
                Log.Write("local update failed (" + e.Message + ") – the whole document will be read when you pause, or before a search");
                return null;
            }
        }

        /// <summary>עדכון נקודתי אחרי הקלדה: שתי פסקאות "עוגן" שלא השתנו – אחת לפני התחום שבו הוקלד ואחת אחריו –
        /// נמצאות במסמך לפי הטקסט שלהן, ורק מה שביניהן נקרא מחדש ומוחלף בטקסט השמור. התוצאה זהה לקריאה של כל
        /// המסמך. כל ספק (עוגן שלא נמצא, אורך שלא מתאים, הערת שוליים שנוספה) – null, והמסמך נקרא כולו בשקט.</summary>
        RawText ReadLocal(DocState s, out string why)
        {
            var sw = Stopwatch.StartNew();
            Word.Document doc = s.Doc;
            DocText text = s.Text;
            RawText old = s.Raw;
            DocNotes notes = old.Notes ?? new DocNotes();
            int keys = Typing.EditKeys;
            int end1 = doc.Content.End;
            long d = (long)end1 - s.ReadEnd;

            // התחום שבו הוקלד: מה שנרשם בין הבחירות, ועוד ההקלדה מאז הבחירה האחרונה
            // (עריכה בלי מקלדת – הדבקה או מחיקה בעכבר – ניכרת בשינוי של אורך המסמך)
            if (keys == s.ReadEditKeys && d == 0) { why = "no typing and the same length"; return null; }
            long lo = s.EditLo, hi = s.EditHi, slack = s.EditSlack + Math.Abs(d);
            int places = s.EditCount;
            if (s.SelStory != 0)
            {
                if (s.SelStory == 1 && keys != s.SelKeys) s.NotesStale = true;       // הוקלד בהערות – יתעדכנו בנפרד
            }
            else if (keys != s.SelKeys || end1 != s.SelDocEnd)
            {
                places++;
                long burst = Math.Abs((long)unchecked(keys - s.SelKeys));
                long margin = burst + Math.Abs((long)end1 - s.SelDocEnd);
                lo = Math.Min(lo, s.SelStart - margin);
                hi = Math.Max(hi, s.SelEnd + margin);
                slack += margin + (s.SelEnd - s.SelStart);
            }
            if (hi < 0 || lo > hi)
            {
                // לא הוקלד שום דבר בגוף המסמך (רק בהערות, בכותרת עליונה או בתיבת טקסט), והאורך שלו לא השתנה
                if (d != 0) { why = "the place is not known"; return null; }
                return LocalDone(s, old, keys, end1, doc.Saved, sw, null, out why);
            }
            if (places <= 1) slack = 0;          // מקום אחד: אין עריכה אחרת שיכלה להזיז אותו
            lo = Math.Max(0, lo - slack);
            hi = Math.Min(int.MaxValue - 1, hi + slack);
            if (hi - lo > LocalLimit) { why = $"the edited area is large ({hi - lo:N0})"; return null; }
            int n = text.MainCount;
            if (n < 8) { why = "a very short document"; return null; }
            if ((notes.FootRefs != null || notes.EndRefs != null) && !notes.RefsAreRaw)
            { why = "footnotes and endnotes together"; return null; }
            if (doc.Footnotes.Count != notes.FootCount || doc.Endnotes.Count != notes.EndCount)
            { why = "a note was added or removed"; return null; }

            // העוגנים: פסקה לפני התחום ופסקה אחריו, שהטקסט שלהן מספיק ארוך ולא חוזר בסביבה
            int i0 = Anchor(text, text.ParagraphAt((int)lo, null) - 1, -1);
            int i1 = Anchor(text, text.ParagraphAt((int)hi, null) + 2, +1);
            if (i0 == int.MinValue || i1 == int.MinValue) { why = "no distinct paragraph nearby"; return null; }
            int a = 0, b = end1;
            if (i0 >= 0)
            {
                Word.Paragraph p = text.LocateParagraph(doc, i0, end1);
                if (p == null) { why = "the paragraph before was not found"; return null; }
                Word.Range pr = p.Range;
                a = pr.Start;
                Release(pr);
                Release(p);
            }
            if (i1 < n)
            {
                Word.Paragraph p = text.LocateParagraph(doc, i1, end1, (int)Math.Max(int.MinValue / 2, Math.Min(int.MaxValue / 2, d)));
                if (p == null) { why = "the paragraph after was not found"; return null; }
                Word.Range pr = p.Range;
                b = pr.Start;
                Release(pr);
                Release(p);
            }
            if (b <= a || b - a > 2 * LocalLimit) { why = $"the area between the anchors is not usable ({a:N0}–{b:N0})"; return null; }

            // המקומות של העוגנים בטקסט השמור (אותה חלוקה לפסקאות כמו ב-DocText)
            string main = old.Main;
            RawStarts(main, Math.Max(0, i0), i1, out int ra, out int rb);
            if (i1 >= n) rb = main.Length;
            if (ra < 0 || rb < 0 || rb < ra) { why = "the saved text does not match"; return null; }
            if (i0 >= 0 && !DocText.SameText(DocText.Clean(FirstParagraph(main, ra)), text.Texts[i0])
                || i1 < n && !DocText.SameText(DocText.Clean(FirstParagraph(main, rb)), text.Texts[i1]))
            { why = "the saved text does not match"; return null; }

            Word.Range range = doc.Range(a, b);
            string mid = range.Text ?? "";
            Release(range);
            if (i1 < n && !(mid.EndsWith("\r", StringComparison.Ordinal) || mid.EndsWith("\r\a", StringComparison.Ordinal)))
            { why = "the new text does not end at a paragraph"; return null; }
            string was = main.Substring(ra, rb - ra);
            // האורך: מה שהשתנה באורך הקטע חייב להיות בדיוק מה שהשתנה באורך המסמך – אחרת נערך גם מקום אחר
            if (Places(mid) - Places(was) != d) { why = "another place was edited too"; return null; }
            if (Count(mid, '\u0002') != Count(was, '\u0002')) { why = "a note reference changed"; return null; }
            if (doc.Content.End != end1 || Typing.EditKeys != keys) { why = Transient; return null; }

            string now = main;
            if (mid != was)
            {
                var sb = new System.Text.StringBuilder(main.Length - was.Length + mid.Length);
                sb.Append(main, 0, ra).Append(mid).Append(main, rb, main.Length - rb);
                now = sb.ToString();
            }
            DocNotes newNotes = notes;
            if (notes.RefsAreRaw && !ReferenceEquals(now, main))
            {
                // מקומות ההפניות להערות נספרים בטקסט עצמו – סופרים אותם מחדש (ההערות עצמן לא השתנו)
                var marks = new List<int>();
                for (int i = 0; i < now.Length; i++) if (now[i] == '\u0002') marks.Add(i);
                if (marks.Count != (notes.FootRefs ?? notes.EndRefs ?? new int[0]).Length) { why = "a note reference changed"; return null; }
                newNotes = new DocNotes { Footnotes = notes.Footnotes, Endnotes = notes.Endnotes, FootCount = notes.FootCount, EndCount = notes.EndCount, RefsAreRaw = true };
                if (notes.FootRefs != null) newNotes.FootRefs = marks.ToArray();
                else newNotes.EndRefs = marks.ToArray();
            }

            var result = ReferenceEquals(now, main) ? old : new RawText { Main = now, Notes = newNotes };
            return LocalDone(s, result, keys, end1, doc.Saved, sw,
                             $"local update: re-read {mid.Length:N0} chars (paragraphs {Math.Max(0, i0):N0}–{Math.Min(n, i1):N0} of {n:N0})", out why);
        }

        RawText LocalDone(DocState s, RawText result, int keys, int end, bool saved, Stopwatch sw, string what, out string why)
        {
            s.ReadEditKeys = keys;
            s.KeysSeen = keys;
            s.ReadEnd = end;
            s.ReadSaved = saved;
            s.SelChanged = false;
            s.SaveEvent = false;
            s.LastRead = DateTime.Now;
            s.LastReadMs = sw.ElapsedMilliseconds;
            ReadDone(s, result, false);
            if (what != null) Log.Write($"{what} in {sw.ElapsedMilliseconds}ms, instead of {result.Main.Length:N0}");
            why = null;
            return result;
        }

        /// <summary>פסקת עוגן: מהפסקה i בכיוון dir, הראשונה שהטקסט שלה ארוך דיו ואינו חוזר בסביבתה. ‎-1 / MainCount –
        /// הגענו לתחילת המסמך / לסופו (גם זה עוגן); int.MinValue – לא נמצאה.</summary>
        static int Anchor(DocText text, int i, int dir)
        {
            int n = text.MainCount;
            for (int step = 0; step < 40; step++, i += dir)
            {
                if (i < 0) return -1;
                if (i >= n) return n;
                string t = DocText.Norm(text.Texts[i]);
                if (t.Length < 12) continue;
                bool repeated = false;
                for (int j = Math.Max(0, i - 64); j <= Math.Min(n - 1, i + 64) && !repeated; j++)
                    repeated = j != i && text.Texts[j].Length > 0 && DocText.Norm(text.Texts[j]) == t;
                if (!repeated) return i;
            }
            return int.MinValue;
        }

        /// <summary>המקום בטקסט השמור שבו מתחילות הפסקאות p0 ו-p1 (אותה חלוקה כמו DocText.Split: פסקה נגמרת בסוף
        /// פסקה, ובטבלה – בסוף תא). ‎-1 אם אין פסקה כזו.</summary>
        static void RawStarts(string raw, int p0, int p1, out int r0, out int r1)
        {
            r0 = p0 == 0 ? 0 : -1;
            r1 = p1 == 0 ? 0 : -1;
            int para = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                if (raw[i] != '\r') continue;
                if (i + 1 < raw.Length && raw[i + 1] == '\a') i++;
                para++;
                if (para == p0) r0 = i + 1;
                if (para == p1) { r1 = i + 1; return; }
            }
        }

        static string FirstParagraph(string raw, int start)
        {
            if (start >= raw.Length) return "";
            int end = raw.IndexOf('\r', start);
            return end < 0 ? raw.Substring(start) : raw.Substring(start, end - start);
        }

        /// <summary>כמה מקומות במסמך הטקסט תופס: סוף תא בטבלה נקרא כשני תווים אבל הוא מקום אחד.</summary>
        static long Places(string text)
        {
            long n = text.Length;
            for (int i = 0; i + 1 < text.Length; i++)
                if (text[i] == '\r' && text[i + 1] == '\a') { n--; i++; }
            return n;
        }

        static int Count(string text, char c)
        {
            int n = 0;
            foreach (char x in text) if (x == c) n++;
            return n;
        }

        /// <summary>מנה אחת (עד budgetMs) של קריאת הטקסט: גוף המסמך, הערות השוליים והסיום, ומקומות ההפניות –
        /// הכל בקריאות קצרות, שכל אחת מהן נגמרת בסוף פסקה. התוצאה זהה לקריאה אחת של הכל (ReadText).
        /// מחזיר את הטקסט כשהקריאה הסתיימה, אחרת null. אם המסמך נערך באמצע – מתחילים מחדש מאוחר יותר.</summary>
        RawText ReadSlice(DocState s, int budgetMs)
        {
            var sw = Stopwatch.StartNew();
            Word.Document doc = s.Doc;
            TextRead r = s.Read;
            if (r != null && r.Keys != Typing.EditKeys)
            {
                Log.Write("read: typing in the document while it was being read – starting again when the typing stops");
                s.Read = null;
                s.NotBefore = DateTime.Now.AddSeconds(2);
                return null;
            }
            if (r == null)
            {
                r = new TextRead { Keys = Typing.EditKeys };
                r.End0 = doc.Content.End;
                r.Saved0 = doc.Saved;
                r.Verify = s.LocalUpdates > 0 && s.Raw != null && r.Keys == s.ReadEditKeys && r.End0 == s.ReadEnd
                           && !s.MainStale && !s.NotesStale;
                r.StoryEnd = r.End0;
                s.SelChanged = false;
                s.SaveEvent = false;
                s.Read = r;
            }
            r.Work.Start();
            r.Slices++;
            try
            {
                while (r.Phase < 5 && sw.ElapsedMilliseconds < budgetMs)
                {
                    ReadStep(doc, r);
                    r.Failures = 0;
                }
            }
            catch (COMException e)
            {
                // Word עסוק – ממשיכים מאותו מקום בעוד רגע. כישלון שחוזר שוב ושוב: בגוף המסמך – חוזרים לקריאה
                // אחת של הכל (כמו פעם); בהערות – ממשיכים בלעדיהן
                r.Failures++;
                if (r.Phase == 0)
                {
                    if (r.Failures >= 15)
                    {
                        s.QuietFailures = 3;
                        s.Read = null;
                        Log.Write("read: reading in slices keeps failing – reading in one call instead: " + e.Message);
                    }
                    throw;
                }
                if (r.Failures < 3) throw;
                Log.Write("notes: " + e.Message);
                if (r.Notes != null) r.Notes.FootRefs = r.Notes.EndRefs = null;
                r.Phase = 5;
            }
            finally
            {
                r.Work.Stop();
                r.Longest = Math.Max(r.Longest, sw.ElapsedMilliseconds);
            }
            if (r.Phase < 5) return null;

            s.Read = null;
            if (r.Keys != Typing.EditKeys || doc.Content.End != r.End0 || (r.Saved0 && !doc.Saved))
            {
                Log.Write("read: the document changed while it was being read – starting again");
                s.NotBefore = DateTime.Now.AddSeconds(2);
                return null;
            }
            DocNotes notes = r.Notes ?? new DocNotes();
            s.ReadEditKeys = r.Keys;
            s.KeysSeen = r.Keys;
            s.ReadEnd = r.End0;
            s.ReadSaved = r.Saved0;
            s.LastRead = DateTime.Now;
            s.LastReadMs = r.Work.ElapsedMilliseconds;
            Log.Write($"read {r.Raw.Length:N0} chars" +
                      (notes.Empty ? "" : $" + {notes.FootCount:N0} footnotes ({notes.Footnotes.Length:N0} chars), {notes.EndCount:N0} endnotes ({notes.Endnotes.Length:N0} chars)" +
                                          (notes.FootRefs == null && notes.EndRefs == null ? ", reference places unknown" : "")) +
                      $" quietly: {r.Work.ElapsedMilliseconds}ms of work in {r.Slices} slices ({r.Chunks} reads) over {r.Since.ElapsedMilliseconds:N0}ms, longest slice {r.Longest}ms");
            if (r.Verify)
            {
                // אימות: המסמך לא נערך מאז העדכון הנקודתי האחרון, ולכן הקריאה המלאה צריכה לתת בדיוק אותו טקסט
                bool same = string.Equals(s.Raw.Main, r.Raw, StringComparison.Ordinal)
                            && s.Raw.Notes.Footnotes == notes.Footnotes && s.Raw.Notes.Endnotes == notes.Endnotes;
                if (same) s.Confirmed++;
                else
                {
                    // לא אמור לקרות; אם קרה – במסמך הזה לא סומכים יותר על עדכון נקודתי (עד שייפתח מחדש)
                    s.Confirmed = 0;
                    s.LocalOff = true;
                }
                Log.Write(same ? $"local updates ({s.LocalUpdates}) confirmed by the full read"
                               : $"local updates ({s.LocalUpdates}) MISSED a change – corrected by the full read; local updates are off for this document");
            }
            var result = new RawText { Main = r.Raw, Notes = notes };
            ReadDone(s, result, true);
            return result;
        }

        static void ReadStep(Word.Document doc, TextRead r)
        {
            DocNotes n = r.Notes;
            switch (r.Phase)
            {
                case 0:
                    if (r.Pos < r.StoryEnd) { ReadChunk(doc, r, r.Main, 0); return; }
                    r.Raw = r.Main.ToString();
                    n = r.Notes = new DocNotes();
                    n.FootCount = doc.Footnotes.Count;
                    n.EndCount = doc.Endnotes.Count;
                    if (n.FootCount == 0 && n.EndCount == 0) { r.Phase = 5; return; }
                    StartStory(doc, r, 1);
                    return;
                case 1:
                    if (r.Pos < r.StoryEnd) { ReadChunk(doc, r, r.Foot, 1); return; }
                    n.Footnotes = r.Foot.ToString();
                    StartStory(doc, r, 2);
                    return;
                case 2:
                    if (r.Pos < r.StoryEnd) { ReadChunk(doc, r, r.End, 2); return; }
                    n.Endnotes = r.End.ToString();
                    StartRefs(doc, r);
                    return;
                case 3:
                    if (r.RefIndex < n.FootCount && r.Iter.MoveNext())
                    {
                        var f = (Word.Footnote)r.Iter.Current;
                        Word.Range fr = f.Reference;
                        n.FootRefs[r.RefIndex++] = fr.Start;
                        Release(fr);
                        Release(f);
                        return;
                    }
                    if (r.RefIndex != n.FootCount) throw new COMException("footnotes changed while reading");
                    r.Iter = doc.Endnotes.GetEnumerator();
                    r.RefIndex = 0;
                    r.Phase = 4;
                    return;
                case 4:
                    if (r.RefIndex < n.EndCount && r.Iter.MoveNext())
                    {
                        var e = (Word.Endnote)r.Iter.Current;
                        Word.Range er = e.Reference;
                        n.EndRefs[r.RefIndex++] = er.Start;
                        Release(er);
                        Release(e);
                        return;
                    }
                    if (r.RefIndex != n.EndCount) throw new COMException("endnotes changed while reading");
                    r.Iter = null;
                    r.Phase = 5;
                    return;
            }
        }

        /// <summary>מתחילים לקרוא את הערות השוליים (1) או הסיום (2); אם אין – ממשיכים הלאה.</summary>
        static void StartStory(Word.Document doc, TextRead r, int kind)
        {
            DocNotes n = r.Notes;
            if (kind == 1 && n.FootCount == 0) kind = 2;
            if (kind == 2 && n.EndCount == 0) { StartRefs(doc, r); return; }
            Word.Range story = doc.StoryRanges[kind == 1 ? Word.WdStoryType.wdFootnotesStory : Word.WdStoryType.wdEndnotesStory];
            r.Pos = story.Start;
            r.StoryEnd = story.End;
            Release(story);
            r.Phase = kind;
        }

        /// <summary>מקום סימן ההפניה של כל הערה – אותו כלל כמו ב-ReadNotes: מהתו ‎\u0002‎ בגוף כשיש רק סוג אחד של
        /// הערות, אחרת מ-Word (הערה אחרי הערה, במנות).</summary>
        static void StartRefs(Word.Document doc, TextRead r)
        {
            DocNotes n = r.Notes;
            string raw = r.Raw;
            var marks = new List<int>();
            for (int i = 0; i < raw.Length; i++) if (raw[i] == '\u0002') marks.Add(i);
            r.Phase = 5;
            if (n.EndCount == 0 && marks.Count == n.FootCount) { n.FootRefs = marks.ToArray(); n.RefsAreRaw = true; }
            else if (n.FootCount == 0 && marks.Count == n.EndCount) { n.EndRefs = marks.ToArray(); n.RefsAreRaw = true; }
            else if (n.FootCount + n.EndCount <= 3000)
            {
                n.FootRefs = new int[n.FootCount];
                n.EndRefs = new int[n.EndCount];
                r.RefIndex = 0;
                r.Iter = doc.Footnotes.GetEnumerator();
                r.Phase = 3;
            }
        }

        static Word.Range StoryRange(Word.Document doc, int kind, int start, int end)
        {
            if (kind == 0) return doc.Range(start, end);
            Word.Range range = doc.StoryRanges[kind == 1 ? Word.WdStoryType.wdFootnotesStory : Word.WdStoryType.wdEndnotesStory];
            range.SetRange(start, end);
            return range;
        }

        /// <summary>קריאה אחת קצרה: מהמקום הנוכחי עד סוף הפסקה שבה נגמרים Chunk התווים הבאים (גבול בסוף פסקה –
        /// כדי שהחיבור של הקריאות יהיה בדיוק הטקסט של קריאה אחת). גודל הקריאה מתכוונן לפי הזמן שהיא לקחה.</summary>
        static void ReadChunk(Word.Document doc, TextRead r, System.Text.StringBuilder into, int kind)
        {
            int want = (int)Math.Min((long)r.Pos + r.Chunk, r.StoryEnd);
            int end = want;
            if (want < r.StoryEnd)
            {
                try
                {
                    Word.Range at = StoryRange(doc, kind, want, want);
                    Word.Paragraph para = at.Paragraphs.First;
                    if (para != null)
                    {
                        Word.Range pr = para.Range;
                        end = Math.Max(want, Math.Min(pr.End, r.StoryEnd));
                        Release(pr);
                        Release(para);
                    }
                    Release(at);
                }
                catch (COMException) { end = want; }        // אין פסקה במקום הזה – גבול באמצע
            }
            var clock = Stopwatch.StartNew();
            Word.Range range = StoryRange(doc, kind, r.Pos, end);
            string text = range.Text ?? "";
            Release(range);
            long ms = clock.ElapsedMilliseconds;
            into.Append(text);
            r.Pos = end;
            r.Chunks++;
            if (ms > ReadChunkMs) r.Chunk = Math.Max(2000, r.Chunk / 2);
            else if (ms * 2 < ReadChunkMs) r.Chunk = Math.Min(200000, r.Chunk + r.Chunk / 2);
        }

        const int FullIdleMs = 30000;           // קריאה של כל המסמך ברקע – רק אחרי חצי דקה בלי הקלדה
        const int SettleSeconds = 6;            // עריכה בעכבר: כמה זמן המסמך צריך להיות יציב לפני העדכון
        const int ReadSliceMs = 20;             // מנה אחת של קריאת טקסט ברקע
        const int ReadChunkMs = 10;             // היעד לקריאה אחת מ-Word בתוך המנה

        /// <summary>מנה אחת של קריאת הטקסט ברקע. כשהקריאה מסתיימת – הטקסט עובר לבנייה (בתהליכון אחר).</summary>
        void BeginRead(DocState s, int budgetMs)
        {
            bool stale = s.MainStale || s.NotesStale;
            RawText raw = null;
            if (s.Read == null)
            {
                // קודם עדכון נקודתי: רק הפסקאות שסביב המקום שבו הוקלד. קריאה של כל המסמך (במנות שקטות) – רק
                // בפתיחה, לאימות, או כשיש שינוי שלא ידוע איפה הוא – וגם אז לא בזמן העבודה: כשהמשתמש נח חצי
                // דקה, או כשהוא עובר לחיפוש בחלונית (Urgent).
                bool allowed = s.Urgent || TypingIdleMs() >= FullIdleMs;
                if (s.FullCheck && !allowed) s.FullCheck = false;      // המשתמש חזר לעבוד – הקריאה המלאה תחכה
                if (!s.FullCheck && !stale && Fresh(s)) { s.NeedsRead = s.Urgent = false; return; }
                bool full = s.Text == null || s.FullCheck || (stale && allowed);
                if (!full)
                {
                    raw = TryLocal(s);
                    if (raw == null && !allowed)
                    {
                        s.NeedsRead = false;               // מחכה: Watch יבקש שוב כשהמשתמש ינוח
                        return;
                    }
                }
            }
            if (raw != null) { }
            else if (s.QuietFailures >= 3) raw = ReadText(s);   // (נדיר) הקריאה במנות לא עובדת במסמך הזה
            else
            {
                try { raw = ReadSlice(s, budgetMs); }
                catch (COMException) { throw; }            // Word עסוק – מנסים שוב בעוד רגע (Tick)
                catch (Exception e)
                {
                    s.QuietFailures++;
                    s.Read = null;
                    s.NotBefore = DateTime.Now.AddSeconds(2);
                    Log.Error("quiet read", e);
                    return;
                }
            }
            if (raw == null) return;                       // ממשיכים במנה הבאה
            s.Urgent = false;
            DocText previous = s.Text;
            if (previous != null) Reread(s);
            string path = null;
            try { path = s.Doc.FullName; } catch { }
            s.Path = HeadingCache.HasIdentity(path) ? path : null;
            bool saved = s.ReadSaved;
            s.NeedsRead = false;
            s.Reading = true;
            s.Error = null;
            Background(() =>
            {
                try
                {
                    DocText dt;
                    CacheEntry cached = null;
                    bool trusted = false;
                    if (previous != null)
                        dt = previous.TextHash == raw.Hash ? previous : DocText.Build(raw.Main, previous, raw.Notes);
                    else
                    {
                        // פתיחה: מה שנשמר בדיסק מהפעם הקודמת שהמסמך הזה היה פתוח
                        cached = s.Path != null ? HeadingCache.Load(s.Path) : null;
                        if (cached != null)
                        {
                            dt = DocText.Build(raw.Main, cached.Snap, raw.Notes);
                            trusted = cached.Verified && saved && dt.TextHash == cached.Snap.TextHash
                                      && HeadingCache.FileStamp(s.Path, out long ticks, out long size)
                                      && ticks == cached.FileTicks && size == cached.FileSize;
                        }
                        else dt = DocText.Build(raw.Main, (DocText)null, raw.Notes);
                    }
                    Post(() =>
                    {
                        s.Reading = false;
                        if (!_docs.Contains(s)) return;
                        bool fileCheck = false;
                        if (cached != null)
                        {
                            // מסמך שכבר נפתח: הכותרות שנשמרו בתוקף, ורק הפסקאות שהשתנו נבדקות. אין קריאה מלאה של
                            // כל המסמך ב-Word – לא אחרי יום, ולא אחרי שבוע (זה מה שגרם ל"טעינה מחדש" בפתיחה).
                            // קובץ docx שמור שהשתנה מאז (למשל נערך במחשב אחר) – הכותרות מושוות גם לקובץ עצמו,
                            // ברכיב העזר, בלי עבודה של Word.
                            fileCheck = !trusted && saved && IsDocxFile(s.Path);
                            s.LastFullScan = cached.VerifiedAt > 0 ? new DateTime(cached.VerifiedAt, DateTimeKind.Utc).ToLocalTime() : default(DateTime);
                            s.Unverified = !trusted;
                            s.NeedsVerify = false;
                            Log.Write(trusted
                                ? $"cache: document unchanged since last time – {dt.Headings} headings ready without reading them"
                                : $"cache: document changed since last time – {dt.Headings} headings kept, {dt.Changed.Length} changed paragraphs to check"
                                  + (fileCheck ? ", the rest compared with the file (no Word work)" : " (no full re-read)"));
                        }
                        Adopt(s, dt, previous);
                        string docx = null;
                        if (!dt.HasLevels && saved && IsDocxFile(s.Path))
                        {
                            docx = s.Path;
                            s.DocxPending = true;
                            s.DocxSince = DateTime.Now;
                        }
                        BeginIndex(s, dt, docx);
                        if (fileCheck && docx == null) BeginFileCheck(s, dt, s.Path);
                    });
                }
                catch (Exception e)
                {
                    Post(() => { s.Reading = false; s.Error = e.Message; Log.Error("read", e); });
                }
            });
        }

        /// <summary>גרסה חדשה של הטקסט: נשמרת, והכותרות ייקראו אם צריך – בפעם הראשונה כולן, ואחרי עריכה (או
        /// כשהרמות הגיעו מהדיסק) רק הפסקאות שהשתנו; אם לא השתנתה אף פסקה עם טקסט – כלום.</summary>
        void Adopt(DocState s, DocText dt, DocText previous)
        {
            if (dt == s.Text) return;
            s.Text = dt;
            if (dt != previous || !dt.HasLevels)
            {
                s.Scan = null;
                if (dt.HasLevels && dt.Changed.Length == 0)
                {
                    s.NeedsHeadings = false;
                    if (s.NeedsVerify) Wake(s, 300);
                    else SaveCache(s);
                    return;
                }
                s.NeedsHeadings = true;
                s.TouchOnly = false;
                s.HeadingProgress = 0;
                Wake(s, 300);
            }
        }

        static bool IsDocxFile(string path)
        {
            if (!HeadingCache.IsLocalFile(path)) return false;
            string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            return ext == ".docx" || ext == ".docm" || ext == ".dotx" || ext == ".dotm";
        }

        /// <summary>רמות הכותרות מקובץ ה-docx הגיעו: כל כותרת לפסקה שלה. אם הכל התאים – הכותרות מוכנות בלי
        /// שום עבודה של Word; אחרת – בדיקה ב-Word ברקע (רק בשביל מה שלא התאים זה עדיין חוסך הרבה).</summary>
        void ApplyFileHeadings(DocState s, DocText dt, Dictionary<string, object> reply, long ms)
        {
            s.DocxPending = false;
            if (!_docs.Contains(s)) return;
            if (!Ok(reply) || !reply.ContainsKey("headings") || !(reply["headings"] is System.Collections.IList list))
            {
                Log.Write("headings from file: not available (" + (reply != null && reply.ContainsKey("error") ? reply["error"] : "?") + ") – reading them in Word");
                Wake(s, 0);
                return;
            }
            if (s.Text == null || s.Text.TextHash != dt.TextHash || s.Text.HasLevels)
            {
                Wake(s, 0);                                      // המסמך השתנה בינתיים, או שהכותרות כבר נקראו
                return;
            }
            var headings = new List<object[]>(list.Count);
            foreach (object h in list)
                if (h is System.Collections.IList x && x.Count >= 3) headings.Add(new[] { x[0], x[1], x[2] });
            int[] levels = s.Text.MatchFileHeadings(headings, out int unmatched);
            int fileParas = reply.ContainsKey("paras") ? Convert.ToInt32(reply["paras"]) : -1;
            bool exact = unmatched == 0 && fileParas == s.Text.MainCount;
            s.Scan = null;
            s.Text = s.Text.WithLevels(levels);
            s.NeedsHeadings = false;
            s.HeadingProgress = 1;
            // לא הכל התאים (או שמספר הפסקאות שונה) – בדיקה מלאה ב-Word ברקע, בלי לעכב את החיפוש
            s.NeedsVerify = !exact;
            s.Unverified = !exact;
            if (exact) s.LastFullScan = DateTime.Now;
            Log.Write($"headings from file: {s.Text.Headings} of {headings.Count} matched ({unmatched} not matched; " +
                      $"{fileParas:N0} paragraphs in the file, {s.Text.MainCount:N0} in Word) in {ms}ms – " +
                      (exact ? "no Word work needed" : "checking in Word in the background"));
            BeginIndex(s, s.Text);
            SaveCache(s);
            if (s.NeedsVerify) Wake(s, 500);
        }

        /// <summary>מסמך שנפתח שוב, והרמות שנשמרו לא בטוחות: קוראים את הכותרות מקובץ ה-docx (ברכיב העזר,
        /// אחרי שמפת החיפוש מוכנה) ומשווים. אם הן מסכימות – אין שום סריקה של המסמך ב-Word.</summary>
        void BeginFileCheck(DocState s, DocText dt, string docxPath)
        {
            s.FileCheck = true;
            s.FileReply = null;
            Background(() =>
            {
                // רכיב העזר עונה לבקשה אחת בכל פעם: קודם מפת החיפוש (כדי שאפשר יהיה לחפש מיד), ואז הקובץ
                for (int i = 0; i < 100 && (s.Indexing || s.IndexedKey == null) && s.Error == null; i++) Thread.Sleep(100);
                var t = Stopwatch.StartNew();
                Dictionary<string, object> reply;
                try { reply = Call(new Dictionary<string, object> { ["cmd"] = "docx_headings", ["path"] = docxPath }, true, null, 20000); }
                catch (Exception e) { reply = new Dictionary<string, object> { ["ok"] = false, ["error"] = e.Message }; }
                long ms = t.ElapsedMilliseconds;
                Post(() => ApplyFileCheck(s, dt.TextHash, reply, ms));
            });
        }

        void ApplyFileCheck(DocState s, string textHash, Dictionary<string, object> reply, long ms)
        {
            if (!_docs.Contains(s) || !s.FileCheck) return;
            DocText cur = s.Text;
            if (!Ok(reply) || !reply.ContainsKey("headings") || !(reply["headings"] is System.Collections.IList list)
                || cur == null || cur.TextHash != textHash || !cur.HasLevels)
            {
                // אין קובץ לקרוא ממנו, או שהמסמך כבר נערך בינתיים – נשארים עם הכותרות שנשמרו (בלי קריאה מלאה)
                s.FileCheck = false;
                s.FileReply = null;
                Log.Write("check against the file: not possible – keeping the saved headings");
                return;
            }
            var headings = new List<object[]>(list.Count);
            int listed = 0;
            foreach (object h in list)
                if (h is System.Collections.IList x && x.Count >= 3)
                {
                    headings.Add(new[] { x[0], x[1], x[2] });
                    int level = Convert.ToInt32(x[1]);
                    if (level >= 1 && level <= 9 && DocText.Norm(Convert.ToString(x[0])).Length > 0) listed++;
                }
            int[] file = cur.MatchFileHeadings(headings, out int unmatched);
            int fileParas = reply.ContainsKey("paras") ? Convert.ToInt32(reply["paras"]) : -1;
            bool exact = unmatched == 0 && fileParas == cur.MainCount;
            if (!exact && s.NeedsHeadings)
            {
                s.FileReply = reply;            // קודם הפסקאות שהשתנו נבדקות ב-Word (מעט), ואז משווים (Finish)
                s.FileReplyText = textHash;
                return;
            }
            s.FileCheck = false;
            s.FileReply = null;
            int have = 0, differ = 0;
            for (int i = 0; i < file.Length; i++)
            {
                int known = cur.Levels[i];
                if (known >= 1 && known <= 9) have++;
                if (i < cur.MainCount ? (exact ? file[i] != known : file[i] > 0 && file[i] != known) : false) differ++;
                if (i >= cur.MainCount) file[i] = known;               // הערות שוליים – לא מהקובץ
            }
            if (exact)
            {
                // כל כותרת בקובץ נמצאה במקומה: הקובץ הוא המסמך – הרמות שלו הן הנכונות
                s.Scan = null;
                s.NeedsHeadings = false;
                s.TouchOnly = false;
                s.HeadingProgress = 1;
                if (differ > 0) s.Text = cur.WithLevels(file);
            }
            else if (differ > 0)
            {
                // הקובץ שמור והוא המסמך: כותרת שנמצאה בקובץ ברמה אחרת – מתקנים לפי הקובץ (בלי קריאה מלאה ב-Word)
                var merged = (int[])cur.Levels.Clone();
                for (int i = 0; i < cur.MainCount && i < file.Length; i++)
                    if (file[i] > 0) merged[i] = file[i];
                s.Text = cur.WithLevels(merged);
            }
            s.NeedsVerify = false;
            s.Unverified = false;
            s.LastFullScan = DateTime.Now;
            Log.Write($"check against the file: {s.Text.Headings} headings " + (differ > 0 ? $"({differ} corrected from the file)" : "confirmed")
                      + $" ({have} known, {listed} in the file, {unmatched} not matched) in {ms}ms – no Word work needed");
            SaveCache(s);
            if (differ > 0)
            {
                BeginIndex(s, s.Text);
                try { HeadingsChanged?.Invoke(s.Doc); }
                catch (Exception e) { Log.Error("headings changed", e); }
            }
        }

        void Wake(DocState s, int delayMs)
        {
            DateTime when = DateTime.Now.AddMilliseconds(delayMs);
            if (s.NotBefore < when) s.NotBefore = when;
            _timer.Interval = TickMs;
            _timer.Start();
        }

        /// <summary>מעקב ברקע (גם כשהחלונית סגורה): מסמך שנערך – מתעדכן כשההקלדה נעצרת; מקומות שבהם הסמן היה –
        /// נבדקים לכותרות כשהמשתמש לא מקליד. בלי שום קריאה ל-Word כשאין סימן לעריכה, חוץ מבדיקה זולה של
        /// האורך והשמירה פעם בכמה שניות (עריכה בעכבר: הדבקה, גרירה, מחיקה בלי הזזת הסמן).</summary>
        void Watch()
        {
            int typing = TypingIdleMs();
            if (typing < 1500 || FocusGuard.MouseBusy()) return;
            DateTime now = DateTime.Now;
            foreach (var s in _docs)
            {
                if (s.Text == null || s.Reading || s.NeedsRead || s.NeedsHeadings || s.Scan != null || s.DocxPending) continue;
                bool edited = KeysPending(s);
                if (!edited && (now - s.LastWatch).TotalSeconds >= 3)
                {
                    s.LastWatch = now;
                    try
                    {
                        if (WordAvailable())
                        {
                            edited = FocusGuard.Run(() =>
                            {
                                int end = s.Doc.Content.End;
                                if (end != s.WatchEnd) { s.WatchEnd = end; s.ChangedAt = now; }
                                return end != s.ReadEnd || (s.ReadSaved && !s.Doc.Saved);
                            });
                            // עריכה בלי מקלדת (הדבקה גדולה, גרירה, כמה פעולות ברצף): מעדכנים רק אחרי שאורך המסמך
                            // לא השתנה כמה שניות – לא באמצע
                            if (edited && (now - s.ChangedAt).TotalSeconds < SettleSeconds) edited = false;
                        }
                    }
                    catch (COMException) { }
                }
                if (edited && !s.MainStale)
                {
                    // לא אחרי כל הפסקה קצרה בכתיבה: רק כשלא מקלידים 8 שניות (ובמסמך שקריאתו ארוכה – עד 30).
                    // מי שעובר לחלונית החיפוש לפני כן – מתעדכן מיד (Poke).
                    int wait = (int)Math.Min(30000, 8000 + 8 * s.LastReadMs);
                    if (typing >= wait)
                    {
                        s.NeedsRead = true;
                        Wake(s, 0);
                    }
                }
                else if (!edited && s.Touched.Count > 0 && typing >= 3000)
                    CheckTouched(s);                              // סגנון כותרת שהוחל במקום שבו הסמן היה?
                // אחרי עדכונים נקודתיים, כשהמשתמש נח: קריאה מלאה אחת, במנות שקטות – מאמתת שלא הוחמץ שינוי.
                // אחרי שלושה אימותים שאישרו הכל – רק פעם ב-10 דקות (העדכון הנקודתי עובד במסמך הזה).
                // וגם: שינוי שלא התעדכן נקודתית (חיפוש והחלפה, הערות שוליים…) – נקרא רק עכשיו, כשהמשתמש נח.
                bool waiting = s.MainStale || s.NotesStale;
                bool verify = !edited && s.LocalUpdates > 0 && (now - s.LastRead).TotalSeconds >= 30
                              && (s.Confirmed < 3 || (now - s.LastFull).TotalMinutes >= 10);
                if (!s.NeedsRead && !s.NeedsHeadings && typing >= FullIdleMs && (waiting || verify))
                {
                    s.FullCheck = true;
                    s.NeedsRead = true;
                    Wake(s, 0);
                }
            }
        }

        void BeginIndex(DocState s, DocText dt, string docxPath = null)
        {
            if (docxPath != null)
            {
                // קודם הכותרות מהקובץ (מהיר), ורק אחר כך מפת החיפוש – רכיב העזר עונה לבקשה אחת בכל פעם
                Background(() =>
                {
                    var t = Stopwatch.StartNew();
                    Dictionary<string, object> reply;
                    try { reply = Call(new Dictionary<string, object> { ["cmd"] = "docx_headings", ["path"] = docxPath }, true, null, 20000); }
                    catch (Exception e) { reply = new Dictionary<string, object> { ["ok"] = false, ["error"] = e.Message }; }
                    long ms = t.ElapsedMilliseconds;
                    Post(() =>
                    {
                        ApplyFileHeadings(s, dt, reply, ms);
                        if (s.Text != null) BeginIndex(s, s.Text);
                    });
                });
                return;
            }
            if (s.IndexedKey == dt.Key || s.Indexing) return;
            s.Indexing = true;
            s.IndexProgress = 0;
            Background(() =>
            {
                try
                {
                    var t0 = Stopwatch.StartNew();
                    var reply = Ask(new Dictionary<string, object> { ["cmd"] = "index", ["doc"] = dt.Key }, dt, true,
                                    f => s.IndexProgress = f, IdOf(s));
                    bool ok = Ok(reply);
                    bool fromDisk = ok && reply.ContainsKey("cached") && reply["cached"] is bool b && b && !reply.ContainsKey("sent");
                    Post(() =>
                    {
                        s.Indexing = false;
                        if (ok) s.IndexedKey = dt.Key;
                        else s.Error = reply.ContainsKey("error") ? Convert.ToString(reply["error"]) : "שגיאה";
                        if (ok && _docs.Contains(s)) PersistKey(s, dt.Key, false);     // נשמר מיד, לא רק בסגירה
                        bool patchedFull = reply.ContainsKey("sent") && reply.ContainsKey("patched") && reply["patched"] is bool pf && pf;
                        string how = fromDisk ? " (search map was already on disk)"
                                   : patchedFull ? " (all paragraphs sent; only the changed ones were built)"
                                   : reply.ContainsKey("sent") ? " (all paragraphs sent and built)"
                                   : reply.ContainsKey("normalized") ? $" (only {reply["normalized"]} changed paragraphs sent)"
                                   : " (saved copy, nothing sent)";
                        Log.Write($"index {dt.Texts.Count:N0} paragraphs ({dt.Headings} headings) in {t0.ElapsedMilliseconds}ms ok={ok}{how}");
                        if (s.Text != null && s.Text.Key != s.IndexedKey && ok) BeginIndex(s, s.Text);
                        else if (ok && _docs.Contains(s) && s.Text != null && s.Text.Key == dt.Key)
                        {
                            try { TextIndexed?.Invoke(s.Doc); }
                            catch (Exception e) { Log.Error("text indexed", e); }
                        }
                    });
                }
                catch (Exception e)
                {
                    Post(() => { s.Indexing = false; s.Error = e.Message; Log.Error("index", e); });
                }
            });
        }

        // ================================================================ שמירה בדיסק
        /// <summary>שומר את מה שידוע על המסמך (טביעות אצבע של הפסקאות ורמות הכותרות), לפתיחה הבאה.</summary>
        void SaveCache(DocState s)
        {
            DocText dt = s.Text;
            string path = s.Path;
            if (path == null || dt == null || !dt.HasLevels || s.NeedsHeadings) return;
            bool saved;
            try { saved = FocusGuard.Run(() => s.Doc.Saved); }
            catch { saved = false; }
            // "מאומת" רק אם הרמות נקראו במלואן מהמסמך, והמסמך עכשיו זהה לקובץ שבדיסק
            bool verified = saved && !s.Unverified && !s.NeedsVerify;
            DocSnapshot snap = dt.Snapshot();
            long verifiedAt = s.Unverified || s.NeedsVerify || s.LastFullScan == default(DateTime) ? 0 : s.LastFullScan.ToUniversalTime().Ticks;
            Track(Background(() =>
            {
                var entry = new CacheEntry { Snap = snap, VerifiedAt = verifiedAt };
                entry.Verified = HeadingCache.FileStamp(path, out entry.FileTicks, out entry.FileSize) && verified;
                HeadingCache.Save(path, entry);
            }));
        }

        // ================================================================ הכותרות, במנות קצרות
        static HeadingScan NewScan(DocText t, DocState s)
        {
            var touch = new List<int[]>(s.Touched);
            s.Touched.Clear();
            if (t.HasLevels && t.Changed.Length <= IncrementalLimit)
                return new HeadingScan { Text = t, Levels = (int[])t.Levels.Clone(), Phase = 3, Changed = t.Changed, Touch = touch, Found = t.Headings };
            return new HeadingScan { Text = t, Levels = new int[t.Texts.Count] };      // מעבר מלא – בודק הכל ממילא
        }

        /// <summary>מנה אחת של קריאת הכותרות (עד budgetMs). מחזיר true כשהסתיים.</summary>
        bool HeadingSlice(DocState s, int budgetMs)
        {
            if (s.Text == null) { s.NeedsHeadings = s.NeedsVerify = false; return true; }
            var sw = Stopwatch.StartNew();
            var scan = s.Scan;
            if (scan == null || scan.Text != s.Text)
            {
                scan = s.NeedsHeadings
                    ? NewScan(s.Text, s)
                    : new HeadingScan { Text = s.Text, Levels = new int[s.Text.Texts.Count], Verify = true };
                scan.EditsAtStart = s.Edits;
                s.Scan = scan;
            }
            scan.Time.Start();
            bool done = false;
            try
            {
                int docEnd = s.Doc.Content.End;
                while (!done && sw.ElapsedMilliseconds < budgetMs)
                {
                    if (scan.Phase == 0)
                    {
                        done = WalkStep(s, scan);
                    }
                    else
                    {
                        if (scan.OutlineIndex >= scan.Changed.Length && scan.Touch != null && scan.TouchIndex < scan.Touch.Count)
                        {
                            CheckTouchedRange(s, scan, scan.Touch[scan.TouchIndex++], docEnd);
                            continue;
                        }
                        if (scan.OutlineIndex >= scan.Changed.Length)
                        {
                            // רוב הפסקאות שנערכו לא נמצאו במסמך (משהו השתנה מאוד) – קוראים את כל הכותרות
                            if (scan.Checked >= 5 && scan.Missed * 5 > scan.Checked)
                            {
                                Log.Write($"headings: {scan.Missed} of {scan.Checked} changed paragraphs not found – reading all headings");
                                var full = new HeadingScan { Text = scan.Text, Levels = new int[scan.Text.Texts.Count], EditsAtStart = s.Edits };
                                full.Time.Start();
                                scan.Time.Stop();
                                scan = s.Scan = full;
                                continue;
                            }
                            done = true;
                            break;
                        }
                        int i = scan.Changed[scan.OutlineIndex++];
                        scan.Checked++;
                        Word.Paragraph p = scan.Text.LocateParagraph(s.Doc, i, docEnd);
                        if (p == null) { scan.Missed++; continue; }
                        int level = (int)p.OutlineLevel;                     // 10 = גוף הטקסט
                        scan.Levels[i] = level >= 1 && level <= 9 ? level : 0;
                        if (scan.Levels[i] > 0) scan.Found++;
                        Release(p);
                    }
                    scan.Failures = 0;
                }
            }
            catch (Exception e)
            {
                // Word עסוק (חלון דו-שיח, עריכה בתא…), או שהפסקה שעמדנו עליה נמחקה – ממשיכים מהמקום האחרון
                // שידוע; רק אחרי כמה כישלונות רצופים מוותרים
                scan.Failures++;
                Release(scan.Para);
                scan.Para = null;
                Log.Write($"headings: attempt failed ({scan.Failures}): {e.Message}");
                if (scan.Failures < MaxFailures)
                {
                    s.NotBefore = DateTime.Now.AddSeconds(scan.Failures < 3 ? 1 : 3);
                    scan.Time.Stop();
                    return false;
                }
                s.HeadingsError = e.Message;
                scan.Failed = true;
                done = true;
            }
            scan.Time.Stop();
            if (!done) return false;                                      // ממשיכים במנה הבאה

            Release(scan.Para);
            scan.Para = null;
            Finish(s, scan);
            return true;
        }

        /// <summary>פסקה אחת במעבר על המסמך: רמת החלוקה שלה, ואם היא כותרת – גם הטקסט והמקום, כדי לשייך
        /// אותה לפסקה שלה (כמה קריאות קטנות ל-Word; בלי Find ובלי שום שינוי). true כשהגענו לסוף המסמך.</summary>
        bool WalkStep(DocState s, HeadingScan scan)
        {
            if (scan.Para == null)
            {
                if (scan.Started && scan.Resume < 0) return true;           // כבר בסוף
                scan.Para = scan.Started
                    ? s.Doc.Range(scan.Resume, scan.Resume).Paragraphs.First    // אחרי תקלה: מהכותרת האחרונה שנמצאה
                    : s.Doc.Paragraphs.First;
                scan.Started = true;
                if (scan.Para == null) return true;
            }
            Word.Paragraph p = scan.Para;
            int level = (int)p.OutlineLevel;                                 // 10 = גוף הטקסט
            if (level >= 1 && level <= 9)
            {
                Word.Range pr = p.Range;
                int start = pr.Start;
                string clean = DocText.Clean(pr.Text);
                Release(pr);
                if (clean.Trim().Length > 0)
                {
                    int idx = scan.Text.MatchNear(clean, start);
                    if (idx < 0) scan.Unmatched++;
                    else if (scan.Levels[idx] == 0)
                    {
                        scan.Levels[idx] = level;
                        scan.Found++;
                        scan.Text.Learn(idx, start);
                    }
                }
                scan.Resume = start;
            }
            scan.Visited++;
            Word.Paragraph next = p.Next();
            Release(p);
            scan.Para = next;
            if (next == null)
            {
                scan.Resume = -1;
                return true;
            }
            return false;
        }

        /// <summary>הפסקאות במקום שבו הסמן היה: רמת החלוקה של כל אחת (וגם הפסקה שלפני ושאחרי). אם היא שונה
        /// ממה שידוע – פסקה שהפכה לכותרת או הפסיקה להיות כותרת.</summary>
        void CheckTouchedRange(DocState s, HeadingScan scan, int[] place, int docEnd)
        {
            if (scan.TouchChecked >= TouchParagraphs || docEnd <= 1) return;
            int a = Math.Max(0, Math.Min(place[0], docEnd - 1)), b = Math.Max(a, Math.Min(place[1], docEnd - 1));
            Word.Paragraph p = s.Doc.Range(a, a).Paragraphs.First;
            Word.Paragraph before = p?.Previous();
            if (before != null) { CheckTouchedParagraph(scan, before); Release(before); }
            while (p != null && scan.TouchChecked < TouchParagraphs)
            {
                Word.Range r = p.Range;
                int start = r.Start;
                Release(r);
                CheckTouchedParagraph(scan, p);
                Word.Paragraph next = p.Next();
                Release(p);
                p = next;
                if (start > b) break;                                   // גם הפסקה שאחרי – ואז עוצרים
            }
            Release(p);
        }

        void CheckTouchedParagraph(HeadingScan scan, Word.Paragraph p)
        {
            scan.TouchChecked++;
            int level = (int)p.OutlineLevel;                              // 10 = גוף הטקסט
            int now = level >= 1 && level <= 9 ? level : 0;
            Word.Range r = p.Range;
            string clean = DocText.Clean(r.Text);
            int start = r.Start;
            Release(r);
            if (clean.Trim().Length == 0) return;
            int idx = scan.Text.MatchNear(clean, start);
            if (idx < 0 || scan.Levels[idx] == now) return;
            if (scan.Levels[idx] == 0 && now > 0) scan.Found++;
            scan.Levels[idx] = now;
            scan.TouchChanged++;
            if (now > 0) scan.Text.Learn(idx, start);
        }

        static void Release(object com)
        {
            try { if (com != null && Marshal.IsComObject(com)) Marshal.ReleaseComObject(com); } catch { }
        }

        /// <summary>הסריקה הסתיימה: הרמות החדשות נכנסות לשימוש, נשמרות בדיסק, ורכיב העזר מתעדכן.</summary>
        void Finish(DocState s, HeadingScan scan)
        {
            s.Scan = null;
            bool full = scan.Phase != 3;
            if (scan.Verify && scan.Failed)
            {
                // אימות שלא הסתיים: נשארים עם הרמות הידועות, ולא מנסים שוב ושוב
                s.NeedsVerify = false;
                Log.Write("headings: background check did not finish – keeping the known headings");
                return;
            }
            DocText withLevels = scan.Text.WithLevels(scan.Levels);
            bool changed = !scan.Text.HasLevels || withLevels.Key != scan.Text.Key;
            if (s.Text == scan.Text) s.Text = withLevels;
            s.NeedsHeadings = false;
            s.TouchOnly = false;
            s.HeadingProgress = 1;
            if (full)
            {
                s.NeedsVerify = false;
                s.LastFullScan = DateTime.Now;
                s.Unverified = scan.Failed || s.Edits != scan.EditsAtStart;
            }

            var perLevel = new int[10];
            foreach (int l in scan.Levels) if (l > 0 && l < 10) perLevel[l]++;
            var levels = new System.Text.StringBuilder();
            for (int l = 1; l <= 9; l++) if (perLevel[l] > 0) levels.Append($" L{l}={perLevel[l]}");
            if (scan.Phase == 3)
                Log.Write($"headings: {withLevels.Headings} – checked only the {scan.Checked} changed paragraphs " +
                          $"({scan.Missed} not found) and {scan.TouchChecked} paragraphs where the cursor was " +
                          $"({scan.TouchChanged} heading changes){levels} in {scan.Time.ElapsedMilliseconds}ms");
            else
                Log.Write($"headings{(scan.Verify ? " (background check" + (changed ? ", CHANGED" : ", no change") + ")" : "")}: " +
                          $"{withLevels.Headings} ({scan.Visited:N0} paragraphs read, not matched {scan.Unmatched}){levels} " +
                          $"in {scan.Time.ElapsedMilliseconds}ms of work");

            if (s.Text == withLevels)
            {
                BeginIndex(s, s.Text);
                SaveCache(s);                   // מיד, לא רק בסגירה: כך הפתיחה הבאה מתחילה מהמצב האחרון
                if (s.FileReply != null) ApplyFileCheck(s, s.FileReplyText, s.FileReply, 0);
                if (changed && (scan.Verify || scan.TouchChanged > 0))         // באמת נוספה / הוסרה / השתנתה כותרת
                {
                    try { HeadingsChanged?.Invoke(s.Doc); }
                    catch (Exception e) { Log.Error("headings changed", e); }
                }
            }
        }

        public bool HeadingsReady(Word.Document doc)
        {
            var s = Find(doc);
            return s != null && s.Text != null && s.Text.HasLevels && !s.NeedsHeadings;
        }

        public int HeadingsFoundSoFar(Word.Document doc) => Find(doc)?.Scan?.Found ?? 0;

        /// <summary>הטקסט של המסמך עם רמות הכותרות, אם הן כבר ידועות (לרשימת הכותרות בחלונית); אחרת null.</summary>
        public DocText HeadingsText(Word.Document doc)
        {
            var s = Find(doc);
            return s != null && s.Text != null && s.Text.HasLevels && (!s.NeedsHeadings || s.TouchOnly) ? s.Text : null;
        }

        /// <summary>כשבוחרים "כותרות": משלימים את קריאת הכותרות עכשיו (עד budgetMs בכל קריאה).
        /// מחזיר true כשהכותרות מוכנות; אחרת – לקרוא שוב בעוד רגע (בינתיים Word מגיב).</summary>
        public bool EnsureHeadings(Word.Document doc, int budgetMs)
        {
            if (FocusGuard.MouseBusy() || FocusGuard.InWordUi) return false;                 // באמצע סימון בעכבר – אחר כך
            return FocusGuard.Run(() => EnsureHeadingsCore(doc, budgetMs));
        }

        bool EnsureHeadingsCore(Word.Document doc, int budgetMs)
        {
            var s = StateOf(doc);
            // בלי לקרוא כאן את המסמך: קריאה של הכל בבת אחת (ובניית הטקסט) עוצרת את Word לכמה שניות במסמך גדול.
            // מסמך שעוד לא נקרא – נקרא ברקע, בשקט; מסמך שנערך – מתעדכן ברקע כשההקלדה נעצרת (Watch), ולפני
            // חיפוש מהחלונית (UpdatingQuietly).
            if (s.Text == null)
            {
                s.NeedsRead = true;
                Wake(s, 0);
                return false;
            }
            CheckTouched(s);                                  // סגנון כותרת שהוחל במקום שבו הסמן היה?
            if (s.Text.HasLevels && !s.NeedsHeadings) return true;
            if (s.DocxPending && (DateTime.Now - s.DocxSince).TotalSeconds < 20) return false;   // עוד רגע – מהקובץ
            s.DocxPending = false;
            s.NeedsHeadings = true;
            return HeadingSlice(s, budgetMs) && !s.NeedsHeadings;
        }

        // ================================================================ חיפוש (מהחלונית)
        /// <summary>מחפש ברכיב העזר על תהליך נפרד. את הטקסט קוראים מ-Word רק אם ייתכן שהשתנה
        /// (או משתמשים ב-reuse שכבר נקרא). done נקרא בתהליך הראשי עם התשובה והגרסה שבה חיפשו.</summary>
        public void Search(Word.Document doc, Dictionary<string, object> request,
                           Action<Dictionary<string, object>, DocText, Exception> done, DocText reuse = null)
        {
            var s = StateOf(doc);
            DocText previous = s.Text;
            RawText raw = null;
            var clock = Stopwatch.StartNew();
            if (reuse == null) raw = FocusGuard.Run(() => Fresh(s) ? null : ReadText(s));
            long readMs = raw != null ? clock.ElapsedMilliseconds : 0;
            if (raw != null && previous != null) Reread(s);
            DocText known = reuse ?? (raw == null ? previous : null);
            bool headings = reuse == null && request.ContainsKey("headings_only") && request["headings_only"] is bool h && h;
            string docId = IdOf(s);
            Task.Run(() =>
            {
                try
                {
                    DocText dt = known ?? (previous != null && previous.TextHash == raw.Hash ? previous : DocText.Build(raw.Main, previous, raw.Notes));
                    var req = new Dictionary<string, object>(request) { ["cmd"] = "search", ["doc"] = dt.Key };
                    var helperClock = Stopwatch.StartNew();
                    var reply = Ask(req, dt, false, null, docId);
                    reply["timing"] = $"read {readMs}ms, helper {helperClock.ElapsedMilliseconds}ms";
                    Post(() =>
                    {
                        if (_docs.Contains(s) && reuse == null)
                        {
                            Adopt(s, dt, previous);
                            if (Ok(reply) && dt == s.Text)
                            {
                                s.IndexedKey = dt.Key;
                                PersistKey(s, dt.Key, false);
                            }
                            s.NeedsRead = false;
                            CheckTouched(s);              // ברקע: רק הפסקאות שבהן הסמן היה (אם הוחל סגנון כותרת)
                        }
                        done(reply, dt, null);
                    });
                }
                catch (Exception e)
                {
                    Post(() => done(null, null, e));
                }
            });
        }

        static bool Ok(Dictionary<string, object> reply) => reply != null && reply.ContainsKey("ok") && (bool)reply["ok"];

        Dictionary<string, object> Call(Dictionary<string, object> req, bool background, Action<double> progress = null, int timeoutMs = 60000)
        {
            if (progress != null) req["progress"] = true;
            return _json.Deserialize<Dictionary<string, object>>(_helper.Call(_json.Serialize(req), timeoutMs, background, progress));
        }

        /// <summary>שולח לרכיב העזר. הפסקאות נשלחות רק אם הוא לא מכיר את הטקסט הזה – לא מהזיכרון (גרסה
        /// קודמת באותה הפעלה) ולא מהדיסק (מפת חיפוש שנשמרה בפתיחה קודמת).</summary>
        Dictionary<string, object> Ask(Dictionary<string, object> req, DocText dt, bool background, Action<double> progress, string docId = null)
        {
            bool known;
            string sibling = null;
            lock (_sent)
            {
                known = _sent.Contains(dt.Key);
                if (!known)
                    foreach (string k in _sent)
                        if (k.StartsWith(dt.TextHash + "/")) { sibling = k; break; }
            }
            if (!known && sibling != null && dt.HasLevels)
            {
                // אותו טקסט, רק רמות הכותרות השתנו – רכיב העזר משתמש שוב במפת החיפוש שכבר בנה
                var relevel = Call(new Dictionary<string, object> { ["cmd"] = "relevel", ["from"] = sibling, ["doc"] = dt.Key, ["levels"] = dt.Levels }, background);
                if (Ok(relevel))
                {
                    known = true;
                    lock (_sent) _sent.Add(dt.Key);
                }
            }
            Dictionary<string, object> patched = null;
            if (!known && dt.CanPatch)
            {
                // אחרי עריכה: רק הפסקאות שהשתנו (רכיב העזר לוקח את השאר מהגרסה הקודמת – בזיכרון או בדיסק)
                patched = Call(new Dictionary<string, object>
                {
                    ["cmd"] = "patch", ["doc"] = dt.Key, ["text"] = dt.TextHash, ["base"] = dt.BaseTextHash,
                    ["ops"] = dt.PatchOps(), ["levels"] = dt.LevelString(),
                }, background, progress);
                if (Ok(patched))
                {
                    known = true;
                    lock (_sent)
                    {
                        _sent.RemoveWhere(k => k.StartsWith(dt.BaseTextHash + "/", StringComparison.Ordinal));   // שוחררו שם
                        _sent.Add(dt.Key);
                    }
                }
                else patched = null;
            }
            if (!known)
            {
                // אולי מפת החיפוש של הטקסט הזה כבר בדיסק: שולחים רק את טביעת האצבע ואת רמות הכותרות
                req["text"] = dt.TextHash;
                req["levels"] = dt.LevelString();
            }
            var reply = Call(req, background, known ? null : progress);
            if (reply.ContainsKey("need_paras") && known)
            {
                // רכיב העזר הופעל מחדש או פינה את הגרסה מהזיכרון: קודם מהדיסק (בלי לשלוח ולבנות), ורק אחר כך הכל
                lock (_sent) _sent.Remove(dt.Key);
                Log.Write("helper did not have this version in memory – trying its saved copy");
                req["text"] = dt.TextHash;
                req["levels"] = dt.LevelString();
                reply = Call(req, background, progress);
                if (reply.ContainsKey("need_paras") && dt.CanPatch)
                {
                    var p2 = Call(new Dictionary<string, object>
                    {
                        ["cmd"] = "patch", ["doc"] = dt.Key, ["text"] = dt.TextHash, ["base"] = dt.BaseTextHash,
                        ["ops"] = dt.PatchOps(), ["levels"] = dt.LevelString(),
                    }, background, progress);
                    if (Ok(p2))
                    {
                        req.Remove("text");
                        req.Remove("levels");
                        reply = Call(req, background);
                    }
                }
            }
            if (reply.ContainsKey("need_paras"))                  // לא מוכר לרכיב העזר (או שהופעל מחדש / פינה את המסמך)
            {
                req["text"] = dt.TextHash;
                req.Remove("levels");
                req["paras"] = dt.Paras();
                if (docId != null) req["id"] = docId;             // גרסה קודמת של אותו מסמך בדיסק? ייבנה רק מה שהשתנה
                reply = Call(req, background, progress);
                reply["sent"] = true;
            }
            if (patched != null && patched.ContainsKey("normalized") && !reply.ContainsKey("normalized"))
                reply["normalized"] = patched["normalized"];
            if (Ok(reply)) lock (_sent) _sent.Add(dt.Key);
            return reply;
        }

        // ================================================================ עזרים
        void Post(Action a)
        {
            try { _ui.BeginInvoke(a); } catch (Exception e) { Log.Error("post", e); }
        }

        /// <summary>עבודה ברקע שאף אחד לא מחכה לה – בעדיפות נמוכה, כדי לא להפריע ל-Word ולתוכנות אחרות.</summary>
        static Task Background(Action work)
        {
            return Task.Run(() =>
            {
                Thread thread = Thread.CurrentThread;
                ThreadPriority old = thread.Priority;
                try
                {
                    thread.Priority = ThreadPriority.BelowNormal;
                    work();
                }
                finally { thread.Priority = old; }
            });
        }

        /// <summary>Word לא באמצע משהו שאסור להפריע לו: חלון דו-שיח, שמירה או הדפסה ברקע.</summary>
        bool WordAvailable()
        {
            int now = Environment.TickCount;
            if (_mainWindow == IntPtr.Zero || unchecked(now - _mainWindowAt) > 2000)
            {
                using (Process p = Process.GetCurrentProcess()) _mainWindow = p.MainWindowHandle;
                _mainWindowAt = now;
            }
            if (_mainWindow != IntPtr.Zero && !IsWindowEnabled(_mainWindow)) return false;     // חלון דו-שיח פתוח
            try
            {
                var app = _addin.Application;
                if (app.BackgroundSavingStatus != 0 || app.BackgroundPrintingStatus != 0) return false;
            }
            catch (COMException) { return false; }
            return true;
        }

        /// <summary>כמה אלפיות שנייה עברו מאז ההקשה או תזוזת העכבר האחרונה (בכל המחשב).</summary>
        static int IdleMs()
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            if (!GetLastInputInfo(ref info)) return int.MaxValue;
            uint idle = unchecked((uint)Environment.TickCount - info.dwTime);
            return idle > int.MaxValue ? int.MaxValue : (int)idle;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("user32.dll")]
        static extern bool IsWindowEnabled(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int vKey);

        public void Dispose()
        {
            _timer.Stop();
            _timer.Dispose();
            Typing.Stop();
            FocusGuard.Stop();
            foreach (var s in _docs.ToArray()) Persist(s, true);
            _docs.Clear();
            // שמירות שהתחילו כשהמסמכים נסגרו (Word נסגר): מחכים להן רגע, לפני שרכיב העזר נסגר
            try
            {
                Task[] left;
                lock (_saving) left = _saving.ToArray();
                if (left.Length > 0 && !Task.WaitAll(left, 6000)) Log.Write("shutdown: saving to disk did not finish in time");
            }
            catch (Exception e) { Log.Write("shutdown: " + e.Message); }
            try { _ui.Dispose(); } catch { }
        }
    }
}
