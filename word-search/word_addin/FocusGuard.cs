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
