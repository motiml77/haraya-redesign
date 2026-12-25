// חלונית החיפוש שבצד המסמך: מחברת את התצוגה (PaneView) ל-Word ולרכיב החיפוש.
//
// הסמן במסמך זז אך ורק כשהמשתמש בוחר תוצאה בעצמו: לחיצה על תוצאה (או Enter עליה), או לחצני
// "הבאה / הקודמת" (⌄ ⌃ / F3). חיפוש – בהקלדה, ב-Enter או בשינוי אפשרות – רק מציג תוצאות.
//
// היענות: החיפוש עצמו רץ ברכיב העזר על תהליך נפרד; בתהליך הראשי של Word נעשים רק קריאת הטקסט
// (ורק אם המסמך השתנה מאז הקריאה הקודמת), הצגת התוצאות (רשימה מצוירת שמציירת רק מה שעל המסך)
// והקפיצה לתוצאה במסמך.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Word = Microsoft.Office.Interop.Word;

namespace HebDocSearch.WordAddin
{
    public class SearchPane : UserControl
    {
        readonly ThisAddIn _addin;
        readonly Word.Window _window;
        readonly Word.Document _doc;
        readonly PaneView _view = new PaneView { Dock = DockStyle.Fill };
        readonly Timer _timer = new Timer { Interval = 600 };
        readonly Timer _live = new Timer { Interval = 450 };     // חיפוש תוך כדי הקלדה (כמו ב-Word)
        readonly Timer _countOther = new Timer { Interval = 700 };
        Tuple<DocText, bool, int> _pendingCount;
        const int FirstResults = 300;                        // מה שמוצג מיד
        const int MaxResults = 5000;                         // השאר נטען ברקע, אחרי שהחיפוש "נרגע"
        int _total;                                          // כמה תוצאות יש בסך הכל
        string _note = "";                                   // הודעה על התוצאות (למשל: לא צמודות – מאותה פסקה)
        bool _loadingAll, _outlineResync;
        string _refreshedFor;                                // הגרסה האחרונה שבשבילה התוצאות רועננו
        string _outlineKey;                                  // הגרסה שרשימת הכותרות המוצגת נבנתה ממנה
        readonly Timer _headingsRetry = new Timer { Interval = 150 };   // השלמת קריאת הכותרות במנות
        readonly Timer _readRetry = new Timer { Interval = 60 };        // המסמך מתעדכן בשקט – מחפשים כשהוא מוכן
        readonly Stopwatch _readWait = new Stopwatch();
        readonly Timer _cursorSync = new Timer { Interval = 250 };      // הכותרת שהסמן תחתיה – רגע אחרי שהסמן נעצר
        bool _outlineDirty;                                  // הסמן זז בזמן שהרשימה לא הוצגה
        int _lastWidth, _initialWidth, _savedWidth;           // רוחב החלונית – נשמר רק אחרי גרירה של המשתמש
        readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        DocText _searched;                       // הגרסה של המסמך שבה נמצאו התוצאות
        List<ResultItem> _items = new List<ResultItem>();
        int _current = -1;
        string _lastKey;                         // השאילתה + האפשרויות של התוצאות המוצגות
        bool _busy, _again, _loading;
        int _generation, _ticks;

        internal SearchPane(ThisAddIn addin, Word.Window window, Word.Document doc)
        {
            _addin = addin;
            _window = window;
            _doc = doc;
            Controls.Add(_view);
            _view.ApplyTheme(Theme.Current());
            _view.SubmitRequested += OnSubmit;
            // "הבאה / הקודמת" – ממשיכים מהתוצאה שסומנה ברשימה (גם אם סומנה בחיצים בלי לעבור אליה)
            _view.NavigateRequested += d => Go((_view.List.SelectedIndex >= 0 ? _view.List.SelectedIndex : _current) + d);
            _view.ResultActivated += i => Go(i);
            _view.PopOutRequested += PopOut;
            _view.OptionsChanged += OnOptionsChanged;
            _view.ModeChanged += OnOptionsChanged;
            _view.QueryCleared += Reset;
            _view.ThemeModeChanged += mode =>
            {
                // הלחצן בחלונית: כהה / בהיר בלי קשר ל-Word (או חזרה – כמו ב-Word). חל על כל החלוניות, ונשמר.
                Theme.Forced = mode;
                _view.ApplyTheme(Theme.Current());
                SaveSettings();
            };
            // בזמן כתיבה במסמך לא עושים כלום. כשעוברים לשדה החיפוש – אם המסמך נערך, מתעדכנים עכשיו (רק השינויים)
            _view.Search.Box.Enter += (s, e) => _addin.Preparer?.Poke(_doc);
            _view.Search.Box.TextChanged += (s, e) =>
            {
                _live.Stop();
                if (_view.Query.Length >= 2) _live.Start();
                else if (_view.Query.Length == 0 && _lastKey != null) Reset();
            };
            _live.Tick += (s, e) =>
            {
                _live.Stop();
                if (_view.Query.Length < 2 || Key() == _lastKey) return;
                // תוך כדי הקלדה מחפשים רק כשמפת החיפוש של המסמך כבר מוכנה לגמרי; אחרת – רק ב-Enter
                if (_addin.Preparer.ReadyForLive(_doc, _view.HeadingsOnly)) RunSearch();
                else _view.ShowHint("לחצו Enter לחיפוש");
            };
            _countOther.Tick += (s, e) =>
            {
                // המספר בלשונית השנייה – רק אחרי שהחיפוש "נרגע" (לא לכל אות שמקלידים), כדי לא לחפש פעמיים
                _countOther.Stop();
                var pending = _pendingCount;
                _pendingCount = null;
                if (pending != null && pending.Item3 == _generation && !_busy)
                {
                    CountOtherMode(pending.Item1, pending.Item2, pending.Item3);
                    LoadAll(pending.Item1, pending.Item2, pending.Item3);
                }
            };
            _readRetry.Tick += (s, e) =>
            {
                _readRetry.Stop();
                if (_view.Query.Length > 0) RunSearch();
                else _readWait.Reset();
            };
            _headingsRetry.Tick += (s, e) =>
            {
                _headingsRetry.Stop();
                if (_view.HeadingsOnly && _view.Query.Length > 0) RunSearch();
            };
            LoadSettings();
            Reset();
            _timer.Tick += (s, e) => Tick();
            _timer.Start();
            if (_addin.Preparer != null)
            {
                _addin.Preparer.HeadingsChanged += OnHeadingsChanged;
                _addin.Preparer.CursorMoved += OnCursorMoved;
                _addin.Preparer.TextIndexed += OnTextIndexed;
            }
            _cursorSync.Tick += (s, e) => { _cursorSync.Stop(); SyncOutlineToCursor(); };
        }

        // ================================================================ הכותרת שהסמן תחתיה
        /// <summary>הסמן זז במסמך: אם מוצגת רשימת הכותרות – אחרי רגע (כשהסמן נעצר) מסומנת בה הכותרת שהסמן
        /// נמצא תחתיה, כמו בחלונית הניווט של Word. בזמן הקלדה לא קוראים כלום מהמסמך.</summary>
        void OnCursorMoved(Word.Document doc)
        {
            if (IsDisposed || !ReferenceEquals(doc, _doc)) return;
            if (!Visible || !OutlineWanted) { _outlineDirty = true; return; }
            _cursorSync.Stop();
            _cursorSync.Start();
        }

        void SyncOutlineToCursor()
        {
            _outlineDirty = false;
            if (IsDisposed || !Visible || !OutlineWanted || _items.Count == 0 || !_items[0].Outline || _searched == null) return;
            // עוד מקלידים, או באמצע סימון / גרירה בעכבר – אחר כך (קריאה מהמסמך באמצע סימון מפריעה לו)
            // וגם כשהמיקוד בחלק אחר של Word (חיפוש בחלונית הניווט) – כדי לא לאפס את החיפוש של Word
            if (Typing.IdleMs < 200 || FocusGuard.MouseBusy(400) || FocusGuard.InWordUi) { _cursorSync.Start(); return; }
            DocText text = _searched;
            int para = -1;
            try
            {
                para = FocusGuard.Run(() =>
                {
                    Word.Selection sel = _window.Selection;
                    if (sel == null || sel.StoryType != Word.WdStoryType.wdMainTextStory) return -1;
                    int pos = sel.Start;
                    string paraText = null;
                    Word.Paragraphs ps = sel.Paragraphs;
                    if (ps.Count > 0)
                    {
                        Word.Range r = ps[1].Range;
                        if (r.End - r.Start < 4000) paraText = r.Text;               // פסקה ארוכה מאוד – רק לפי המיקום
                    }
                    return text.ParagraphAt(pos, paraText);
                });
            }
            catch (Exception ex) { Log.Write("outline cursor: " + ex.Message); return; }
            if (para < 0) return;
            // הכותרת האחרונה שלפני הסמן (או הפסקה של הכותרת עצמה)
            int lo = 0, hi = _items.Count - 1, found = -1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (_items[mid].Para <= para) { found = mid; lo = mid + 1; }
                else hi = mid - 1;
            }
            // (אחרי רענון של הרשימה – כותרת שנוספה או נמחקה – מספרי השורות זזו, ולכן מסמנים שוב גם אם המספר זהה)
            if (found < 0 || (found == _current && !_outlineResync)) return;
            _outlineResync = false;
            // כשהרשימה נפתחת – הכותרת שבה הסמן נמצא באמצע הרשימה; אחר כך, כשהסמן זז – לאמצע רק אם היא מחוץ למסך
            var reveal = _current < 0 ? ResultList.Reveal.Center : ResultList.Reveal.CenterIfHidden;
            _current = found;
            _view.SetCurrent(found, _items.Count, reveal);
        }

        /// <summary>האימות ברקע גילה שהכותרות במסמך השתנו (למשל פסקה שהפכה לכותרת): אם מוצגות עכשיו תוצאות
        /// של חיפוש בכותרות – מחפשים שוב, כדי שיהיו נכונות. לא נוגע בסמן במסמך.</summary>
        void OnHeadingsChanged(Word.Document doc)
        {
            if (IsDisposed || !ReferenceEquals(doc, _doc) || !Visible) return;
            if (OutlineWanted) ShowOutline(true);          // תוצאות של חיפוש מתרעננות ב-OnTextIndexed
        }

        /// <summary>המסמך השתנה (טקסט או כותרות) והגרסה החדשה מוכנה לחיפוש: אם מוצגות תוצאות – מחפשים שוב בשקט,
        /// ברכיב העזר בלבד (בלי קריאה ל-Word), והרשימה מתעדכנת במקום: בלי תוצאות של טקסט שנמחק, ועם מה שנוסף.</summary>
        void OnTextIndexed(Word.Document doc)
        {
            if (IsDisposed || !ReferenceEquals(doc, _doc) || !Visible || _busy) return;
            if (_lastKey == null || _view.Query.Length == 0 || Key() != _lastKey || _searched == null) return;
            DocText text = _addin.Preparer.IndexedText(_doc);
            if (text == null || text.Key == _searched.Key || text.Key == _refreshedFor) return;
            _refreshedFor = text.Key;                                 // פעם אחת לכל גרסה (גם אם הרענון נכשל)
            int generation = _generation;
            string key = _lastKey;
            bool headings = _view.HeadingsOnly;
            try
            {
                _addin.Preparer.Search(_doc, Request(headings, Math.Max(FirstResults, Math.Min(_items.Count, MaxResults))), (reply, t, error) =>
                {
                    if (IsDisposed || generation != _generation || _busy || Key() != key) return;
                    if (error != null || reply == null || !(reply.ContainsKey("ok") && (bool)reply["ok"])) return;
                    _searched = text;
                    ShowResults(reply, text, headings, true);
                    Log.Write($"results refreshed after the document changed: {reply["total"]} hits");
                    _pendingCount = Tuple.Create(text, headings, generation);
                    _countOther.Stop();
                    _countOther.Start();
                }, text);
            }
            catch (Exception ex) { Log.Error("refresh results", ex); }
        }

        /// <summary>יש יותר תוצאות ממה שהוצג מיד: השאר נטען ברקע (ברכיב העזר), והרשימה מתארכת במקום.</summary>
        void LoadAll(DocText text, bool headings, int generation)
        {
            int want = Math.Min(_total, MaxResults);
            if (_loadingAll || _items.Count == 0 || _items.Count >= want || text == null) return;
            _loadingAll = true;
            try
            {
                _addin.Preparer.Search(_doc, Request(headings, want), (reply, t, error) =>
                {
                    _loadingAll = false;
                    if (IsDisposed || generation != _generation || _busy) return;
                    if (error != null || reply == null || !(reply.ContainsKey("ok") && (bool)reply["ok"])) return;
                    ShowResults(reply, text, headings, true);
                    Log.Write($"all results loaded: {_items.Count:N0} of {_total:N0}");
                }, text);
            }
            catch (Exception ex)
            {
                _loadingAll = false;
                Log.Error("load all", ex);
            }
        }

        internal void FocusSearch()
        {
            BeginInvoke(new Action(_view.FocusSearch));
        }

        /// <summary>כל ~חצי שנייה: ערכת הנושא של Office (אם הוחלפה) ומצב ההכנה של המסמך. בלי גישה למסמך.</summary>
        void Tick()
        {
            if (!Visible) return;
            if (++_ticks % 4 == 1)                              // ערכת הנושא – כל ~2.5 שניות מספיק
            {
                var theme = Theme.Current();
                if (theme != _view.CurrentTheme) _view.ApplyTheme(theme);
            }
            if (_addin.Preparer != null) _view.SetDocStatus(_addin.Preparer.Status(_doc));
            if (OutlineWanted && !_busy) RefreshOutline();
            else if (_lastKey != null && !_busy) OnTextIndexed(_doc);       // (אם האירוע הוחמץ, למשל כשהחלונית הייתה סגורה)
            // רוחב החלונית: נשמר כשהמשתמש גורר את הקצה (אחרי שהגרירה נעצרה)
            if (_initialWidth == 0 && Width > 50) _initialWidth = _savedWidth = Width;
            if (Width != _lastWidth) _lastWidth = Width;                       // עדיין נגרר
            else if (_initialWidth > 0 && Math.Abs(Width - _savedWidth) > 4)
            {
                _savedWidth = Width;
                SaveSettings();
            }
        }

        void Reset()
        {
            _generation++;
            _items = new List<ResultItem>();
            _current = -1;
            _lastKey = null;
            _outlineKey = null;
            if (OutlineWanted) ShowOutline(false);
            else _view.ShowIdle(_addin.Preparer?.Status(_doc) ?? "");
        }

        // ================================================================ רשימת הכותרות
        /// <summary>לשונית "חיפוש בכותרות" בלי מילות חיפוש: מציגים את כל הכותרות של המסמך.</summary>
        bool OutlineWanted => _view.HeadingsOnly && _view.Query.Length == 0;

        /// <summary>מהשעון: הכותרות נקראו בינתיים, או שהמסמך השתנה – מעדכנים את הרשימה (נשארים במקום).</summary>
        void RefreshOutline()
        {
            DocText text = _addin.Preparer?.HeadingsText(_doc);
            if (text == null)
            {
                // הכותרות עוד לא נקראו (מסמך שנפתח עכשיו) – מקדמים את הקריאה, במנה קצרה. לא בזמן הקלדה:
                // ההכנה ברקע ממשיכה ממילא, במנות שלא מורגשות
                if (Typing.IdleMs < 1000) return;
                try { _addin.Preparer?.EnsureHeadings(_doc, 40); }
                catch (Exception ex) { Log.Error("outline", ex); }
                return;
            }
            if (text.Key != _outlineKey) ShowOutline(true);
        }

        /// <summary>כל הכותרות, לפי הסדר, כל אחת מוזחת לפי הרמה שלה. לחיצה – מעבר לכותרת במסמך (כמו תוצאה).</summary>
        void ShowOutline(bool refresh)
        {
            DocText text = _addin.Preparer?.HeadingsText(_doc);
            if (text == null)
            {
                _outlineKey = null;
                _items = new List<ResultItem>();
                _view.ShowMessage("", "קורא את הכותרות של המסמך…", new[] { "הרשימה תופיע כאן מיד כשהן ייקראו." }, false);
                return;
            }
            var items = new List<ResultItem>();
            for (int i = 0; i < text.MainCount; i++)
            {
                int level = text.Levels[i];
                if (level < 1 || level > 9) continue;
                string t = text.Texts[i];
                int a = 0, b = t.Length;
                while (a < b && char.IsWhiteSpace(t[a])) a++;
                while (b > a && char.IsWhiteSpace(t[b - 1])) b--;
                if (b <= a) continue;
                var item = new ResultItem
                {
                    Number = items.Count + 1, Para = i, Level = level, HeadingHit = true, Outline = true, Covered = 1, Terms = 1,
                };
                item.Ranges.Add(new[] { a, b });
                item.Snippet.Add(new Seg { Text = t.Substring(a, b - a), Kind = 0 });
                items.Add(item);
            }
            _searched = text;
            _outlineKey = text.Key;
            if (items.Count == 0)
            {
                _items = items;
                _view.ShowMessage("אין כותרות", "אין במסמך כותרות", new[]
                {
                    "כותרות הן פסקאות בסגנונות 'כותרת 1' עד 'כותרת 9', או פסקאות עם רמת חלוקה.",
                    "בלשונית 'תוצאות' מחפשים בכל הטקסט.",
                }, false);
                _view.SetTabCount(true, 0);
                return;
            }
            bool same = refresh && _items.Count > 0 && _items[0].Outline;
            _items = items;
            if (!same) _current = -1;
            _view.ShowOutline(items, same);
            _outlineResync = same;
            _cursorSync.Stop();
            _cursorSync.Start();                                      // מיד מסמנים איפה הסמן נמצא
        }

        // ================================================================ חיפוש
        string Key()
        {
            return string.Join("|", _view.Query, _view.Forms, _view.Spelling, _view.Distance, _view.Near, _view.Ordered, _view.HeadingsOnly);
        }

        /// <summary>Enter בשדה החיפוש: רק מחפש (אם השאילתה או האפשרויות השתנו). לא מזיז את הסמן במסמך.</summary>
        void OnSubmit(bool shift)
        {
            _live.Stop();
            if (_view.Query.Length == 0) return;
            if (Key() != _lastKey || _items.Count == 0) RunSearch();
        }

        void OnOptionsChanged()
        {
            if (_loading) return;
            SaveSettings();
            if (_view.Query.Length > 0 && _lastKey != null) RunSearch();
            else if (_view.Query.Length == 0) Reset();          // מעבר בין הלשוניות בלי חיפוש: הסבר / רשימת הכותרות
        }

        Dictionary<string, object> Request(bool headingsOnly, int limit)
        {
            return new Dictionary<string, object>
            {
                ["query"] = _view.Query,
                ["headings_only"] = headingsOnly,
                ["limit"] = limit,
                ["options"] = new Dictionary<string, object>
                {
                    ["forms"] = PaneView.FormKeys[_view.Forms],
                    ["spelling"] = PaneView.SpellKeys[_view.Spelling],
                    ["distance"] = PaneView.DistKeys[_view.Distance],
                    ["near"] = _view.Near,
                    ["ordered"] = _view.Ordered,
                },
            };
        }

        void RunSearch()
        {
            if (_view.Query.Length == 0) return;
            if (_busy) { _again = true; return; }          // החיפוש הבא ירוץ כשהנוכחי יסתיים
            _busy = true;
            _again = false;
            int generation = ++_generation;
            string key = Key();
            bool headings = _view.HeadingsOnly;
            var sw = Stopwatch.StartNew();
            _headingsRetry.Stop();
            _readRetry.Stop();
            try
            {
                // המסמך נערך מאז שנקרא: הוא מתעדכן בשקט (במנות קצרות, בלי לעצור את Word), ומחפשים כשהוא מוכן.
                // רק אם זה לא מסתיים תוך כמה שניות – קוראים אותו בבת אחת, כמו קודם.
                if (_readWait.ElapsedMilliseconds < 8000 && _addin.Preparer.UpdatingQuietly(_doc))
                {
                    if (!_readWait.IsRunning) _readWait.Start();
                    _view.BeginSearch(_readWait.ElapsedMilliseconds > 300, "מעדכן את המסמך…");
                    _busy = false;
                    _readRetry.Start();
                    return;
                }
                _readWait.Reset();
                // "כותרות" לפני שהכותרות נקראו – משלימים עכשיו, במנות קצרות (Word ממשיך להגיב בין המנות)
                if (headings && !_addin.Preparer.HeadingsReady(_doc))
                {
                    int found = _addin.Preparer.HeadingsFoundSoFar(_doc);
                    _view.BeginSearch(true, found > 0 ? $"קורא את הכותרות… ({found:N0} עד עכשיו)" : "קורא את הכותרות של המסמך…");
                    _view.Update();
                    if (!_addin.Preparer.EnsureHeadings(_doc, 200))
                    {
                        _busy = false;
                        _headingsRetry.Start();
                        return;
                    }
                }
                // אם צריך לקרוא את המסמך מחדש (נערך מאז) – "מחפש…" מוצג לפני הקריאה
                bool reading = _addin.Preparer.WillRead(_doc);
                _view.BeginSearch(reading);
                if (reading) _view.Update();
                _addin.Preparer.Search(_doc, Request(headings, FirstResults), (reply, text, error) =>
                {
                    _busy = false;
                    if (IsDisposed) return;
                    if (_again) { RunSearch(); return; }
                    if (generation != _generation) return;
                    try
                    {
                        if (error != null) throw error;
                        if (!(reply.ContainsKey("ok") && (bool)reply["ok"]))
                            throw new Exception(reply.ContainsKey("error") ? Convert.ToString(reply["error"]) : "שגיאה בחיפוש");
                        _searched = text;
                        _lastKey = key;
                        var shown = Stopwatch.StartNew();
                        ShowResults(reply, text, headings);
                        _view.Update();
                        Log.Write($"search '{_view.Query}' headings={headings}: {reply["total"]} hits in {sw.ElapsedMilliseconds}ms" +
                                  (reply.ContainsKey("timing") ? $" ({reply["timing"]}, shown in {shown.ElapsedMilliseconds}ms)" : ""));
                        _pendingCount = Tuple.Create(text, headings, generation);
                        _countOther.Stop();
                        _countOther.Start();
                    }
                    catch (Exception ex) { SearchFailed(ex); }
                });
            }
            catch (Exception ex)
            {
                _busy = false;
                SearchFailed(ex);
            }
        }

        /// <summary>המספר בלשונית השנייה (כמה תוצאות יש בכותרות / בכל הטקסט), בלי לקרוא שוב את המסמך.</summary>
        void CountOtherMode(DocText text, bool headings, int generation)
        {
            if (!headings && (text == null || !text.HasLevels)) return;      // הכותרות עוד לא נקראו – לא מציגים 0 מטעה
            try
            {
                _addin.Preparer.Search(_doc, Request(!headings, 1), (reply, t, error) =>
                {
                    if (IsDisposed || generation != _generation) return;
                    if (error == null && reply != null && reply.ContainsKey("ok") && (bool)reply["ok"])
                        _view.SetTabCount(!headings, Convert.ToInt32(reply["total"]));
                }, text);
            }
            catch (Exception ex) { Log.Error("count", ex); }
        }

        void SearchFailed(Exception ex)
        {
            Log.Error("search", ex);
            _items = new List<ResultItem>();
            _current = -1;
            _lastKey = null;
            _view.ShowMessage("", "לא ניתן לחפש", new[] { ex.Message }, true);
        }

        /// <summary>keep: אותו חיפוש שהתעדכן (עוד תוצאות נטענו, או שהמסמך השתנה) – הרשימה נשארת במקומה,
        /// והתוצאה שסומנה נשארת מסומנת.</summary>
        void ShowResults(Dictionary<string, object> reply, DocText text, bool headings, bool keep = false)
        {
            int total = Convert.ToInt32(reply["total"]);
            int docHeadings = Convert.ToInt32(reply["headings"]);
            int terms = reply.ContainsKey("n_terms") ? Convert.ToInt32(reply["n_terms"]) : 1;
            string relaxed = reply.ContainsKey("relaxed") ? Convert.ToString(reply["relaxed"]) : "";
            int required = reply.ContainsKey("required") ? Convert.ToInt32(reply["required"]) : terms;
            string message = reply.ContainsKey("message") ? Convert.ToString(reply["message"]) : "";
            var hits = (IList)reply["hits"];
            ResultItem marked = keep && _current >= 0 && _current < _items.Count ? _items[_current] : null;
            _items = new List<ResultItem>(hits.Count);
            _current = -1;
            _total = total;
            string noPath = docHeadings > 0 && !headings ? "לפני הכותרת הראשונה" : "";
            foreach (Dictionary<string, object> h in hits)
            {
                var item = new ResultItem
                {
                    Number = _items.Count + 1,
                    Para = Convert.ToInt32(h["para"]),
                    Level = h.ContainsKey("level") ? Convert.ToInt32(h["level"]) : 0,
                    Covered = h.ContainsKey("covered") ? Convert.ToInt32(h["covered"]) : terms,
                    Terms = terms,
                    HeadingHit = headings,
                    NoPathText = noPath,
                };
                foreach (IList r in (IList)h["ranges"])
                    item.Ranges.Add(new[] { Convert.ToInt32(r[0]), Convert.ToInt32(r[1]) });
                if (h.ContainsKey("path") && h["path"] is IList path)
                {
                    var p = new List<string>();
                    foreach (object s in path) p.Add(Convert.ToString(s));
                    item.Path = p.ToArray();
                }
                else if (h.ContainsKey("heading") && Convert.ToString(h["heading"]).Length > 0)
                    item.Path = new[] { Convert.ToString(h["heading"]) };
                foreach (IList seg in (IList)h["snippet"])
                    item.Snippet.Add(new Seg { Text = Convert.ToString(seg[0]), Kind = Convert.ToInt32(seg[1]) });
                // תוצאה בהערת שוליים/סיום: הכותרות שמעל סימן ההפניה, ואחריהן "הערה N"
                if (text != null && text.IsNote(item.Para)) item.Path = text.NotePath(item.Para);
                _items.Add(item);
            }
            if (text != null && text.NoteCount > 0 && !headings)
            {
                // תוצאות בהערות – במקומן בסדר המסמך (אחרי הפסקה שמפנה אליהן), ולא כולן בסוף
                var ordered = new List<ResultItem>(_items);
                ordered.Sort((x, y) => x.Covered != y.Covered ? y.Covered.CompareTo(x.Covered)
                                                             : text.OrderOf(x.Para).CompareTo(text.OrderOf(y.Para)));
                for (int k = 0; k < ordered.Count; k++) ordered[k].Number = k + 1;
                _items = ordered;
            }

            if (_items.Count == 0)
            {
                if (headings && docHeadings == 0)
                    _view.ShowMessage("אין כותרות", "אין במסמך כותרות", new[]
                    {
                        "כותרות הן פסקאות בסגנונות 'כותרת 1' עד 'כותרת 9', או פסקאות עם רמת חלוקה.",
                        "בלשונית 'תוצאות' מחפשים בכל הטקסט.",
                    }, false);
                else
                {
                    // (כשיש כמה מילים, רכיב העזר כבר ניסה גם "באותה פסקה" וגם בלי מילה אחת – ולא נמצא כלום)
                    var tips = new List<string>();
                    // מה שהמנוע אומר (איזו מילה לא נמצאת במסמך, מילה רחבה מדי…) – חוץ ממילה אחת שפשוט לא נמצאה
                    if (message.Length > 0 && !(terms <= 1 && message.StartsWith("לא נמצאו במסמך")))
                        tips.Add(message.EndsWith(".") ? message : message + ".");
                    if (_view.Forms < 2) tips.Add("אפשר להרחיב: מילים ← כל ההטיות.");
                    if (_view.Spelling == 0) tips.Add("או: מילים ← כתיב מלא וחסר.");
                    if (headings) tips.Add($"החיפוש היה בכותרות בלבד ({Words.Headings(docHeadings)}).");
                    _view.ShowMessage(Words.Results(0), "לא נמצאו תוצאות", tips.ToArray(), false);
                }
                _view.SetTabCount(headings, 0);
                return;
            }
            // לא נמצא בדיוק מה שהתבקש – מוצג הקרוב ביותר, וכתוב מה (בשורה שמתחת למספר התוצאות)
            string unit = headings ? "כותרת" : "פסקה";
            _note = relaxed == "paragraph" ? (_view.Distance == 0 ? "לא נמצאו צמודות" : "לא נמצאו במרחק הזה") + $" · מוצגות מאותה {unit}"
                  : relaxed == "partial" ? $"אין {unit} עם כל המילים · מוצגות עם {required} מתוך {terms}"
                  : "";
            _view.ShowResults(_items, total, _note.Length > 0 ? _note : FormsText(reply), keep, _note.Length > 0);    // בלי לגעת בסמן במסמך
            if (marked != null)
            {
                // התוצאה שסומנה: אותה פסקה ואותו מקום בה; ואם הפסקאות זזו – אותו קטע, הקרוב ביותר
                int at = -1;
                string was = SnippetText(marked);
                for (int k = 0; k < _items.Count; k++)
                {
                    var it = _items[k];
                    bool same = it.Para == marked.Para && it.Ranges.Count > 0 && marked.Ranges.Count > 0 && it.Ranges[0][0] == marked.Ranges[0][0];
                    if (same) { at = k; break; }
                    if (SnippetText(it) == was && (at < 0 || Math.Abs(it.Para - marked.Para) < Math.Abs(_items[at].Para - marked.Para))) at = k;
                }
                if (at >= 0)
                {
                    _current = at;
                    _view.SetCurrent(at, _items.Count, null);          // בלי לגלול
                }
            }
        }

        static string SnippetText(ResultItem item)
        {
            var sb = new StringBuilder();
            foreach (var seg in item.Snippet) sb.Append(seg.Text);
            return sb.ToString();
        }

        static string FormsText(Dictionary<string, object> reply)
        {
            if (!reply.ContainsKey("forms") || !(reply["forms"] is IList forms) || forms.Count < 2) return "";
            var sb = new StringBuilder("נמצא: ");
            int shown = 0;
            foreach (IList f in forms)
            {
                if (shown == 6) { sb.Append(" · …"); break; }
                if (shown > 0) sb.Append(" · ");
                sb.Append(Convert.ToString(f[0])).Append(' ').Append(Convert.ToInt32(f[1]).ToString("N0"));
                shown++;
            }
            return sb.ToString();
        }

        // ================================================================ מעבר לתוצאה במסמך
        /// <summary>רק כשהמשתמש בחר תוצאה: לחיצה עליה / Enter עליה ברשימה, או "הבאה / הקודמת".</summary>
        void Go(int i)
        {
            if (_items.Count == 0) return;
            if (i < 0) i = _items.Count - 1;                     // מתחילים מחדש מהסוף / מההתחלה
            if (i >= _items.Count) i = 0;
            _current = i;
            _view.SetCurrent(i, _items.Count);
            var hit = _items[i];
            try
            {
                // המיקוד נשאר בחלונית (כדי שהקלדה לא תגיע למסמך); לעריכה – לוחצים במסמך
                bool found = FocusGuard.Run(() =>
                {
                    Word.Range rng = _searched?.Locate(_doc, hit.Para, hit.Ranges);
                    if (rng == null) return false;
                    _addin.Preparer.SelectInDocument(() =>
                    {
                        rng.Select();
                        try { _window.ScrollIntoView(rng, true); } catch { }
                    });
                    return true;
                });
                if (!found) throw new Exception("הטקסט השתנה מאז החיפוש – חפשו שוב");
            }
            catch (Exception ex)
            {
                Log.Error("select", ex);
                _view.SetNote("לא ניתן להגיע למקום במסמך: " + ex.Message, true);
            }
        }

        // ================================================================ הצג בחלון נפרד (ניסיוני)
        /// <summary>חלון קטן עם כ-80 מילים סביב התוצאה (40 לפני, 40 אחרי). לא מזיז את הסמן במסמך;
        /// "עבור למקום במסמך" בחלון – כמו לחיצה על התוצאה.</summary>
        void PopOut(int i)
        {
            if (i < 0 || i >= _items.Count || _searched == null) return;
            var hit = _items[i];
            try
            {
                var excerpt = _searched.Around(hit.Para, hit.Ranges, 40, 40);
                if (excerpt == null) return;
                float scale = _view.CurrentMetrics?.Scale ?? Assets.SystemScale;
                var win = new ContextWindow(_view.CurrentTheme, scale, hit.Number, hit.Path, excerpt, () => Go(i));
                win.PlaceNear(Cursor.Position);
                win.Show(new WordOwner(FindForm()?.Handle ?? IntPtr.Zero));
                Log.Write($"pop-out result {hit.Number}: {excerpt.Text.Length} chars");
            }
            catch (Exception ex) { Log.Error("pop-out", ex); }
        }

        /// <summary>הבעלים של החלון: החלון של Word, כדי שיישאר מעליו ולא ייעלם מאחוריו.</summary>
        sealed class WordOwner : IWin32Window
        {
            public WordOwner(IntPtr handle) { Handle = handle != IntPtr.Zero ? handle : System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle; }
            public IntPtr Handle { get; }
        }

        // ================================================================ הגדרות
        static string SettingsPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HebWordSearch");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "word-addin.json");
            }
        }

        void LoadSettings()
        {
            _loading = true;
            try
            {
                if (!File.Exists(SettingsPath)) return;
                var s = _json.Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsPath, Encoding.UTF8));
                int Get(string key, int fallback) => s.ContainsKey(key) ? Convert.ToInt32(s[key]) : fallback;
                bool GetB(string key, bool fallback) => s.ContainsKey(key) ? Convert.ToBoolean(s[key]) : fallback;
                _view.SetOptions(Get("forms", 1), Get("spelling", 0), Get("distance", 0), Get("near", 3), GetB("ordered", true), GetB("headings", false));
                string mode = s.ContainsKey("theme") ? Convert.ToString(s["theme"]) : "word";
                Theme.Forced = mode == "dark" ? true : mode == "light" ? (bool?)false : null;
                _view.ApplyTheme(Theme.Current());
                _savedWidth = _lastWidth = _initialWidth = 0;
            }
            catch (Exception e) { Log.Error("settings", e); }
            finally { _loading = false; }
        }

        void SaveSettings()
        {
            try
            {
                var s = new Dictionary<string, object>
                {
                    ["forms"] = _view.Forms,
                    ["spelling"] = _view.Spelling,
                    ["distance"] = _view.Distance,
                    ["near"] = _view.Near,
                    ["ordered"] = _view.Ordered,
                    ["headings"] = _view.HeadingsOnly,
                    ["theme"] = Theme.Forced == null ? "word" : Theme.Forced.Value ? "dark" : "light",
                };
                int logical = SavedWidth();
                if (_initialWidth > 0 && _savedWidth != _initialWidth) logical = (int)Math.Round(_savedWidth / Assets.SystemScale);
                if (logical > 0) s["pane_w"] = logical;
                File.WriteAllText(SettingsPath, _json.Serialize(s), Encoding.UTF8);
            }
            catch { }
        }

        /// <summary>רוחב החלונית שנשמר (בפיקסלים של 100%), או 0.</summary>
        internal static int SavedWidth()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return 0;
                var s = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsPath, Encoding.UTF8));
                return s.ContainsKey("pane_w") ? Math.Max(240, Math.Min(1200, Convert.ToInt32(s["pane_w"]))) : 0;
            }
            catch { return 0; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_addin.Preparer != null)
                {
                    _addin.Preparer.HeadingsChanged -= OnHeadingsChanged;
                    _addin.Preparer.CursorMoved -= OnCursorMoved;
                    _addin.Preparer.TextIndexed -= OnTextIndexed;
                }
                _cursorSync.Dispose();
                _headingsRetry.Stop();
                _headingsRetry.Dispose();
                _readRetry.Stop();
                _readRetry.Dispose();
                _countOther.Stop();
                _countOther.Dispose();
                _timer.Stop();
                _timer.Dispose();
                _live.Stop();
                _live.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
