// שמירה על המיקוד: חלק מהפעולות במודל של Word (קריאת טקסט, בחירה) עלולות להעביר את המיקוד של המקלדת
// למסמך – ואז מה שהמשתמש מקליד בשדה החיפוש נכתב בתוך המסמך.
// כל פעולה כזו עטופה כאן: אם המיקוד זז בזמן הפעולה – הוא מוחזר מיד למקום שבו היה, לפני שהמקשים הבאים
// מטופלים. זה חל על כל חלון של Word, לא רק על החלונית שלנו – גם על שדה החיפוש של Word עצמו (חלונית
// הניווט), כדי שעבודה ברקע לא תפריע לחיפוש שהמשתמש עושה שם.
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HebDocSearch.WordAddin
{
    internal static class FocusGuard
    {
        [DllImport("user32.dll")]
        static extern IntPtr GetFocus();

        [DllImport("user32.dll")]
        static extern IntPtr SetFocus(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

        static uint LastInput()
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            return GetLastInputInfo(ref info) ? info.dwTime : 0;
        }

        /// <summary>לחצן עכבר לחוץ עכשיו (המשתמש לוחץ / מסמן / גורר).</summary>
        public static bool MouseDown => GetAsyncKeyState(0x01) < 0 || GetAsyncKeyState(0x02) < 0 || GetAsyncKeyState(0x04) < 0;

        static int _mouseUpAt = Environment.TickCount - 100000;

        /// <summary>עבודה עם העכבר במסמך: לחצן לחוץ עכשיו, או ששוחרר לפני פחות מ-ms (סיום סימון, לחיצה כפולה).
        /// בזמן הזה לא נוגעים במודל של Word – קריאה באמצע סימון בעכבר מפריעה לו.</summary>
        public static bool MouseBusy(int ms = 500)
        {
            if (MouseDown) { _mouseUpAt = Environment.TickCount; return true; }
            return unchecked(Environment.TickCount - _mouseUpAt) < ms;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder name, int max);

        static IntPtr _classWnd;
        static string _className = "";

        static string ClassOf(IntPtr h)
        {
            if (h == _classWnd) return _className;
            var sb = new System.Text.StringBuilder(64);
            try { GetClassName(h, sb, sb.Capacity); } catch { }
            _classWnd = h;
            return _className = sb.ToString();
        }

        /// <summary>המיקוד בחלק אחר של Word – לא בטקסט של המסמך ולא בחלונית שלנו: שדה החיפוש של חלונית הניווט,
        /// רצועת הכלים, תיבת דו-שיח. בזמן הזה התוסף לא נוגע במסמך בכלל: קריאה מהמודל של Word מזיזה את המיקוד
        /// למסמך, והחיפוש ש-Word עצמו מציג בחלונית הניווט מתאפס. (חלון הטקסט של המסמך: המחלקה ‎_WwG‎.)</summary>
        public static bool InWordUi
        {
            get
            {
                IntPtr f = GetFocus();
                if (f == IntPtr.Zero || Control.FromChildHandle(f) != null) return false;
                return !ClassOf(f).StartsWith("_Ww", StringComparison.Ordinal);
            }
        }

        [DllImport("user32.dll")]
        static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);

        /// <summary>המיקוד בתיבת דו-שיח של Word (חיפוש והחלפה, מאקרו…) – חלון נפרד מהחלון הראשי, בשונה מחלונית
        /// הניווט ומרצועת הכלים. מה שמקלידים שם יכול לשנות טקסט בכל מקום במסמך.</summary>
        public static bool InDialog
        {
            get
            {
                IntPtr f = GetFocus();
                if (f == IntPtr.Zero || Control.FromChildHandle(f) != null) return false;
                IntPtr root = GetAncestor(f, 2);                 // GA_ROOT
                if (root == IntPtr.Zero) return false;
                var sb = new System.Text.StringBuilder(64);
                try { GetClassName(root, sb, sb.Capacity); } catch { return false; }
                return sb.ToString() != "OpusApp";
            }
        }

        /// <summary>המחלקה של החלון שבו המיקוד (ליומן).</summary>
        public static string FocusClass { get { IntPtr f = GetFocus(); return f == IntPtr.Zero ? "" : ClassOf(f); } }

        /// <summary>האם המיקוד כרגע באחד הפקדים של התוסף (שדה החיפוש, הרשימה…).</summary>
        public static bool InAddIn
        {
            get
            {
                IntPtr f = GetFocus();
                return f != IntPtr.Zero && Control.FromChildHandle(f) != null;
            }
        }

        public static void Run(Action action)
        {
            IntPtr before = GetFocus();
            uint input = LastInput();
            try { action(); }
            finally
            {
                // המשתמש לחץ בעכבר בזמן הפעולה (למשל במסמך, כדי להזיז את הסמן או לסמן): המיקוד עבר לשם בכוונה –
                // לא מחזירים אותו. מחזירים רק כש-Word העביר את המיקוד בעצמו.
                bool userClicked = LastInput() != input && MouseBusy(300);
                if (!userClicked && before != IntPtr.Zero && GetFocus() != before && IsWindow(before) && IsWindowVisible(before))
                {
                    SetFocus(before);
                    Log.Write(Control.FromChildHandle(before) != null ? "focus returned to the pane" : "focus returned to Word");
                }
            }
        }

        public static T Run<T>(Func<T> func)
        {
            T result = default(T);
            Run(() => { result = func(); });
            return result;
        }
    }
}
