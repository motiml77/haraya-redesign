""""המפה" – אינדקס הפוך שנשמר ב-SQLite.

    vocab     מילה מנורמלת → מזהה מספרי (אוצר המילים של כל המסמכים)
    postings  (מקטע, מזהה מילה) → מספר המופעים של המילה במקטע, והמופעים עצמם: לכל מסמך – זוגות (פסקה, מיקום)
    segments  המקטעים: כל מקטע הוא קבוצת מסמכים שנקראו יחד ונכתבו בכתיבה אחת
    texts     הטקסט המקורי של כל קובץ (דחוס), להצגת קטעים ולאימות מרחקים
    files     נתיב, זמן שינוי וגודל – כדי לעדכן רק קבצים שהשתנו

חיפוש לא סורק את המסמכים: התבנית רצה על אוצר המילים, המופעים של המילים
שהתאימו נשלפים מ-postings, ובדיקת המרחק והסדר בין המילים נעשית על המיקומים
עצמם – בלי לקרוא טקסט. את הטקסט קוראים רק כדי להציג את התוצאות שעל המסך.

למה מקטעים (ולא שורה לכל מילה בכל מסמך, כמו בגרסה 4):
  * מהירות: מסמך ממוצע הוסיף ~1,500 שורות במקומות מפוזרים בקובץ, וכל שמירה כתבה מחדש חלק גדול ממנו –
    ככל שהמפה גדלה, הבנייה האטה. מקטע נכתב פעם אחת, ברצף, בסוף הקובץ.
  * מקום: המופעים של מילה בכל מסמכי המקטע נשמרים בשורה אחת, דחוסה – בערך שליש מהנפח.
  * מסמך שנקרא מחדש מקבל מזהה חדש; המופעים הישנים שלו נשארים במקטע הישן כ"פסולת" שהחיפוש מתעלם ממנה
    (הוא מחפש רק במזהים של המסמכים הנוכחיים), והתחזוקה (maintain) מפנה אותה: מקטע שכל מסמכיו הוחלפו
    נמחק, מקטע שרובו פסולת נכתב מחדש, ומקטעים קטנים מתאחדים – כך שמספר המקטעים והנפח נשארים קטנים.
"""

import json
import multiprocessing
import os
import sqlite3
import time
import zlib
from array import array
from bisect import bisect_right
from collections import deque
from concurrent.futures import ProcessPoolExecutor
from concurrent.futures import TimeoutError as FutureTimeout
from concurrent.futures.process import BrokenProcessPool
from contextlib import contextmanager

from .extract import DOC_EXTS, DOCX_EXTS, PDF_EXTS, doc_support_available, extract_doc_com, extract_docx
from .normalize import normalize_text

INDEX_VERSION = "5"
SUPPORTED_EXTS = DOCX_EXTS | DOC_EXTS | PDF_EXTS

SCHEMA = """
CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY, value TEXT);
CREATE TABLE IF NOT EXISTS files(
    id INTEGER PRIMARY KEY AUTOINCREMENT, path TEXT UNIQUE NOT NULL, mtime REAL, size INTEGER,
    status TEXT, message TEXT, n_paras INTEGER, seg INTEGER DEFAULT 0, seen REAL DEFAULT 0);
CREATE TABLE IF NOT EXISTS texts(file_id INTEGER PRIMARY KEY, data BLOB);
CREATE TABLE IF NOT EXISTS vocab(id INTEGER PRIMARY KEY, word TEXT UNIQUE NOT NULL);
CREATE TABLE IF NOT EXISTS segments(
    id INTEGER PRIMARY KEY AUTOINCREMENT, state INTEGER DEFAULT 0, base INTEGER DEFAULT 0,
    files INTEGER DEFAULT 0, bytes INTEGER DEFAULT 0);
CREATE TABLE IF NOT EXISTS postings(
    seg INTEGER, word_id INTEGER, n INTEGER, data BLOB,
    PRIMARY KEY(seg, word_id)) WITHOUT ROWID;
CREATE TABLE IF NOT EXISTS baskets(id INTEGER PRIMARY KEY, name TEXT UNIQUE NOT NULL,
    doc_count INTEGER DEFAULT 0);
CREATE TABLE IF NOT EXISTS basket_items(
    basket_id INTEGER, path TEXT, kind TEXT, PRIMARY KEY(basket_id, path));
"""
INDEX_TABLES = ("files", "texts", "vocab", "postings", "segments")

SEG_BUILDING, SEG_ACTIVE, SEG_DELETING = 0, 1, 2      # segments.state
CHUNK_FILES = 64                  # קבוצת קריאה (משימה אחת של תהליך קריאה): עד 64 מסמכים…
CHUNK_BYTES = 6 * 1024 * 1024     # …או 6MB של קבצים
FLUSH_BYTES = 24 * 1024 * 1024    # מקטע נכתב כשנצברו כ-24MB של מופעים מקודדים (אלפי מסמכים רגילים)…
FLUSH_FILES = 6000                # …או 6,000 מסמכים…
FLUSH_SECONDS = 20                # …או אחרי 20 שניות (כדי שמה שכבר נקרא יישמר, וכדי שלא להחזיק כתיבה פתוחה)
MAX_SEGMENTS = 16                 # יותר מזה – הקטנים מתאחדים
FILE_TIMEOUT = 300                # מסמך שקריאתו נמשכת יותר מ-5 דקות – מדלגים עליו (ומסמנים כשגיאה)
KEEP_UNSEEN_DAYS = 30             # מסמך שלא נמצא באף אוסף 30 יום (נמחק, או שהתיקייה הוסרה) – יוצא מהמפה
MERGE_WINDOW = 4000               # איחוד מקטעים: כמה מזהי מילים בכל צעד
RELEASE_MIN_BYTES = 8 * 1024 * 1024   # מקום ריק בקובץ מוחזר לדיסק כשיש ממנו לפחות 8MB (ו-5% מהקובץ)

# תהליכי הקריאה מתחילים "נקיים" (spawn) בכל מערכת, כמו ב-Windows וב-Mac. ב-Linux ברירת המחדל היא העתק של
# התהליך הראשי (fork) – ובתהליך שיש בו תהליכונים ההעתק יכול להיתקע עוד לפני שהתחיל לעבוד.
_PROCESSES = multiprocessing.get_context("spawn")


def is_supported(path: str) -> bool:
    name = os.path.basename(path)
    return not name.startswith("~$") and os.path.splitext(name)[1].lower() in SUPPORTED_EXTS


def _key(p):
    return os.path.normcase(os.path.abspath(p))


def is_excluded(path, excluded, root=None) -> bool:
    """האם המסמך הוחרג – בעצמו או דרך תת-תיקייה שלו (עד תיקיית האוסף root, לא כולל)."""
    if not excluded:
        return False
    k = _key(path)
    stop = _key(root) if root else None
    while k != stop:
        if k in excluded:
            return True
        parent = os.path.dirname(k)
        if parent == k:
            return False
        k = parent
    return False


def _walk_folder(path, stats=None):
    """כל המסמכים בתיקייה ובתתי-התיקיות שלה (בסדר קבוע: קבצי התיקייה, ואז כל תת-תיקייה לפי השם).

    stats: אם ניתן – מתמלא ב-נתיב → (mtime, size) מתוך רשימת התיקייה עצמה. ב-Windows המידע הזה מגיע
    עם הרשימה, בלי פנייה נפרדת לכל קובץ, ולכן הבדיקה אילו מסמכים השתנו כמעט לא עולה כלום.
    """
    found = []
    stack = [path]
    while stack:
        folder = stack.pop()
        try:
            with os.scandir(folder) as it:
                entries = list(it)
        except OSError:
            continue
        files, subdirs = [], []
        for e in entries:
            try:
                if e.is_dir():
                    if not e.name.startswith(".") and not e.is_symlink():
                        subdirs.append(e.name)
                    continue
            except OSError:
                continue
            if is_supported(e.name):
                files.append(e)
        for e in sorted(files, key=lambda e: e.name):
            p = os.path.join(folder, e.name)
            found.append(p)
            if stats is not None:
                try:
                    st = e.stat()
                    stats[p] = (st.st_mtime, st.st_size)
                except OSError:
                    pass
        stack.extend(os.path.join(folder, d) for d in sorted(subdirs, reverse=True))
    return found


def open_for_editing(path) -> bool:
    """האם המסמך פתוח כרגע לעריכה: Word משאיר לידו קובץ בעלים מוסתר (‎~$‎ ואחריו השם, בלי אות או שתיים
    מתחילתו), ו-LibreOffice ‎.~lock.<שם>#‎."""
    folder, name = os.path.split(path)
    names = {"~$" + name, "~$" + name[1:], "~$" + name[2:], ".~lock." + name + "#"}
    return any(os.path.exists(os.path.join(folder, n)) for n in names)


def resolve_basket(items, cache=None, stats=None):
    """פריטי אוסף → (רשומות, קבצים).

    cache: מילון {נתיב_תיקייה: [קבצים]} – אם ניתן, תיקיות שכבר נסרקו לא נסרקות שוב (מתעדכן במקום).
    stats: מילון שמתמלא בגודל ובזמן השינוי של המסמכים בתיקיות שנסרקו עכשיו (ראו _walk_folder).

    items: [(נתיב, סוג)] כשסוג הוא folder / file / exclude (מסמך או תת-תיקייה שהוחרגו).
    רשומות: [(נתיב, סוג, [כל המסמכים שתחתיו])] – לתצוגת תוכן האוסף.
    קבצים: המסמכים שייכללו בחיפוש, ממוינים וללא כפילויות וללא המוחרגים.
    """
    excluded = {_key(p) for p, k in items if k == "exclude"}
    entries, files, seen = [], [], set()
    for path, kind in items:
        if kind == "exclude":
            continue
        found = []
        if kind == "folder":
            if cache is not None and path in cache:
                found = cache[path]
            else:
                found = _walk_folder(path, stats)
                if cache is not None:
                    cache[path] = found
        elif is_supported(path) and os.path.isfile(path):
            found.append(os.path.abspath(path))
        entries.append((path, kind, found))
        for f in found:
            k = _key(f)
            # החרגה חלה רק על מה שבתוך תיקייה; מסמך שנוסף ישירות תמיד נכלל
            if k not in seen and not (kind == "folder" and is_excluded(f, excluded, path)):
                seen.add(k)
                files.append(f)
    return entries, files


def resolve_items(items):
    return resolve_basket(items)[1]


def word_postings(paras):
    """מילה → array[פסקה, מיקום, פסקה, מיקום, ...] ארוז כבתים (מסמך אחד)."""
    words = {}
    for i, para in enumerate(paras):
        for pos, w in enumerate(normalize_text(para[0])):
            lst = words.get(w)
            if lst is None:
                words[w] = [i, pos]
            else:
                lst.append(i)
                lst.append(pos)
    return {w: array("I", lst).tobytes() for w, lst in words.items()}


def pack_paras(paras, level=6) -> bytes:
    return zlib.compress(json.dumps(paras, ensure_ascii=False).encode("utf-8"), level) if paras else b""


# ---------------------------------------------------------------- קידוד המופעים
# שורה של postings = המופעים של מילה אחת בכל מסמכי המקטע, כרצף של "גושים". כל גוש הוא קבוצת מסמכים
# שנקראו יחד בתהליך קריאה אחד (עשרות מסמכים), והוא נכתב כפי שהתהליך ארז אותו:
#     varint(המסמך הראשון של הגוש, יחסית לבסיס של המקטע)  varint(אורך)  בית סוג  מערך המספרים
# מערך המספרים: שלשות (מסמך, פסקה, מיקום) – אחת לכל מופע, ממוינות – כשהמסמך הוא המספר הסידורי שלו בתוך
# הגוש. מזהה המסמך = בסיס המקטע + המסמך הראשון של הגוש + המספר הסידורי. כמעט תמיד כל המספרים קטנים
# מ-65,536 ונשמרים ב-16 סיביות (בית הסוג 0), אחרת ב-32 (בית הסוג 1). השורה כולה נדחסת כשזה משתלם
# (הבית הראשון שלה: 0 – כמו שהיא, 1 – דחוסה).
# כך התהליך הראשי לא נוגע במופעים עצמם: הוא רק מצרף גושים – גם בכתיבה, וגם כשמקטעים מתאחדים.
_SMALL = [bytes((n,)) for n in range(128)]


def _varint(n: int) -> bytes:
    if n < 128:
        return _SMALL[n]
    out = bytearray()
    while n > 0x7F:
        out.append((n & 0x7F) | 0x80)
        n >>= 7
    out.append(n)
    return bytes(out)


def encode_block(triples) -> bytes:
    """רשימה / מערך של שלשות (מסמך, פסקה, מיקום) → בית סוג + המספרים, ב-16 סיביות אם אפשר."""
    try:
        return b"\x00" + array("H", triples).tobytes()
    except OverflowError:
        return b"\x01" + array("I", triples).tobytes()


def decode_block(block):
    """ההפך מ-encode_block → array (של 'H' או 'I') של השלשות."""
    out = array("I" if block[0] else "H")
    out.frombytes(memoryview(block)[1:])
    return out


def pack_row(parts) -> bytes:
    """parts: רצף הבתים של הגושים (כל גוש עם הכותרת שלו) → שורה, דחוסה אם זה משתלם."""
    body = b"".join(parts)
    if len(body) >= 64:
        packed = zlib.compress(body, 3)
        if len(packed) < len(body):
            return b"\x01" + packed
    return b"\x00" + body


def _blocks(data):
    """הגושים של שורה: (המסמך הראשון של הגוש, memoryview של הגוש המקודד)."""
    view = memoryview(zlib.decompress(memoryview(data)[1:]) if data[0] else data)
    at, size = (0 if data[0] else 1), len(view)
    while at < size:
        base = shift = 0
        while True:
            b = view[at]
            at += 1
            base |= (b & 0x7F) << shift
            if b < 0x80:
                break
            shift += 7
        length = shift = 0
        while True:
            b = view[at]
            at += 1
            length |= (b & 0x7F) << shift
            if b < 0x80:
                break
            shift += 7
        yield base, view[at:at + length]
        at += length


def _documents(a):
    """השלשות של גוש, מסמך-מסמך: (המספר הסידורי של המסמך, התחלה, סוף) – במספרי שלשות."""
    ks = a[0::3]
    at, size = 0, len(ks)
    while at < size:
        k = ks[at]
        end = bisect_right(ks, k, at)
        yield k, at, end
        at = end


def _pairs(a, at, end):
    """השלשות at..end של מסמך אחד → array[פסקה, מיקום, פסקה, מיקום, …]."""
    out = array(a.typecode, bytes(2 * (end - at) * a.itemsize))
    out[0::2] = a[3 * at + 1:3 * end:3]
    out[1::2] = a[3 * at + 2:3 * end:3]
    return out


def _failed(path, message, retry=False):
    """תוצאה של מסמך שלא נקרא. retry – תקלה שיכולה לחלוף (הקובץ נעול, בסנכרון): בלי זמן שינוי, ולכן הסריקה
    הבאה תנסה שוב; אחרת – רק כשהקובץ ישתנה."""
    try:
        st = os.stat(path)
        mtime, size = st.st_mtime, st.st_size
    except OSError:
        mtime, size, retry = -1.0, -1, True
    if retry:
        mtime = -1.0
    return {"path": path, "mtime": mtime, "size": size, "paras": b"", "n_paras": 0,
            "status": "error", "message": message}


def read_document(path: str):
    """קורא מסמך אחד → (שורת הקובץ, הפסקאות). אף פעם לא זורק חריגה: מסמך אחד שנכשל לא עוצר את בניית
    המפה של כל השאר. (None, None) – הקובץ כבר לא קיים (נמחק או הועבר בזמן הסריקה)."""
    hook = os.environ.get("HEBSEARCH_TEST_READER")
    if hook:                                             # לבדיקות בלבד: "crash:<שם>" / "hang:<שם>"
        kind, _, name = hook.partition(":")
        if name and name in os.path.basename(path):
            if kind == "crash":
                os._exit(3)
            time.sleep(3600)
    try:
        st = os.stat(path)
    except FileNotFoundError:
        return None, None
    except OSError as e:
        return _failed(path, f"אין גישה לקובץ: {e}", retry=True), None
    res = {"path": path, "mtime": st.st_mtime, "size": st.st_size,
           "paras": b"", "n_paras": 0, "status": "ok", "message": ""}
    ext = os.path.splitext(path)[1].lower()
    if ext in DOCX_EXTS:
        extract = extract_docx
    elif ext in PDF_EXTS:
        try:
            from .pdftext import extract_pdf as extract
            import pymupdf  # noqa: F401
        except ImportError:
            res["status"], res["message"] = "unsupported", "לקריאת PDF יש להתקין את pymupdf"
            return res, None
    else:
        res["status"], res["message"] = "unsupported", "פורמט doc ישן – נדרש וורד מותקן בחלונות"
        return res, None
    try:
        paras = extract(path)
        res["paras"], res["n_paras"] = pack_paras(paras), len(paras)
        return res, paras
    except ValueError as e:  # הודעה ידידותית (PDF סרוק, סיסמה)
        res["status"], res["message"] = "error", str(e)
    except (PermissionError, TimeoutError, ConnectionError) as e:   # נעול / בסנכרון / כונן רשת – ננסה שוב בסריקה הבאה
        return _failed(path, f"אין גישה לקובץ כרגע: {e}", retry=True), None
    except MemoryError:
        return _failed(path, "המסמך גדול מדי לקריאה"), None
    except Exception as e:  # קובץ פגום
        res["status"], res["message"] = "error", f"{type(e).__name__}: {e}"
    return res, None


def make_chunk(documents):
    """documents: [(שורת_קובץ, פסקאות או None)] → "גוש" מוכן לכתיבה:
    {"files": [שורות הקבצים], "words": [מילים], "blocks": [השלשות המקודדות של כל מילה בכל מסמכי הגוש]}.
    פסקאות: רשימת הפסקאות של המסמך (הטקסט ב-[0]), או {מילה: בתים של זוגות (פסקה, מיקום)} שכבר חושבו.
    זו העבודה הכבדה של בניית המפה (מעבר על כל מילה בכל מסמך) – ולכן היא נעשית בתהליכי הקריאה, במקביל."""
    files, acc = [], {}
    for res, paras in documents:
        if res is None:
            continue
        k = len(files)
        files.append(res)
        if not paras or res["status"] != "ok":
            continue
        if isinstance(paras, dict):                      # מילים שכבר נאספו (מסמך של התוסף ל-Word)
            for w, pairs in paras.items():
                a = array("I")
                a.frombytes(pairs)
                triples = array("I", bytes(6 * len(a)))
                triples[0::3] = array("I", [k]) * (len(a) // 2)
                triples[1::3] = a[0::2]
                triples[2::3] = a[1::2]
                lst = acc.get(w)
                if lst is None:
                    acc[w] = triples.tolist()
                else:
                    lst += triples.tolist()
            continue
        for i, para in enumerate(paras):
            for pos, w in enumerate(normalize_text(para[0])):
                lst = acc.get(w)
                if lst is None:
                    acc[w] = [k, i, pos]
                else:
                    lst += (k, i, pos)
    return {"files": files, "words": list(acc), "blocks": [encode_block(lst) for lst in acc.values()]}


def process_chunk(paths):
    """רץ בתהליך קריאה: קורא קבוצת מסמכים ומחזיר אותה כגוש מוכן. "missing" – קבצים שכבר לא קיימים."""
    docs = [read_document(p) for p in paths]
    chunk = make_chunk(docs)
    chunk["missing"] = sum(1 for res, _ in docs if res is None)
    return chunk


def _failed_chunk(paths, message):
    return {"files": [_failed(p, message) for p in paths], "words": [], "blocks": [], "missing": 0}


def _lower_priority():
    """מופעל בתחילת כל תהליך אינדוקס: עדיפות נמוכה, כדי שהמחשב וחלון התוכנה ימשיכו להגיב."""
    try:
        if os.name == "nt":
            import ctypes
            kernel = ctypes.windll.kernel32
            kernel.SetPriorityClass(kernel.GetCurrentProcess(), 0x00004000)   # BELOW_NORMAL_PRIORITY_CLASS
        else:
            os.nice(8)
    except Exception:
        pass


def default_workers() -> int:
    """מספר תהליכי הקריאה: כל הליבות חוץ מאחת (עד 8). הם רצים בעדיפות נמוכה, כך שהמחשב ממשיך להגיב;
    הכתיבה למפה נעשית בתהליך הראשי."""
    return max(1, min(8, (os.cpu_count() or 2) - 1))


def _kill(pool):
    """עוצר מיד את תהליכי הקריאה (אחרי קריסה, או מסמך שנתקע) – shutdown לבדו היה מחכה להם."""
    try:
        for proc in list(getattr(pool, "_processes", {}).values()):
            try:
                proc.kill()
            except Exception:
                pass
    except Exception:
        pass
    try:
        pool.shutdown(wait=False, cancel_futures=True)
    except Exception:
        pass


def _chunks(paths):
    """מחלק את המסמכים לקבוצות קריאה: עד CHUNK_FILES מסמכים או CHUNK_BYTES בתים (מסמך גדול – לבדו)."""
    group, size = [], 0
    for p in paths:
        try:
            n = os.path.getsize(p)
        except OSError:
            n = 0
        if group and (len(group) >= CHUNK_FILES or size + n > CHUNK_BYTES):
            yield group
            group, size = [], 0
        group.append(p)
        size += n
    if group:
        yield group


class _Batch:
    """גושים שנקראו ועוד לא נכתבו: נצברים בזיכרון ונכתבים יחד כמקטע אחד."""

    def __init__(self):
        self.files = []                 # שורות הקבצים, לפי הסדר – המסמך ה-k יקבל את המזהה base + k
        self.rows = {}                  # מילה → חלקי השורה שלה: לכל גוש – כותרת (מסמך ראשון, אורך) ואחריה הגוש
        self.counts = {}                # מילה → מספר המופעים שלה בכל הגושים
        self.bytes = 0
        self.started = time.monotonic()

    def add(self, chunk):
        start = _varint(len(self.files))                 # המסמך הראשון של הגוש, יחסית לתחילת המקטע
        self.files.extend(chunk["files"])
        rows, counts, small = self.rows, self.counts, _SMALL
        total = 0
        for w, block in zip(chunk["words"], chunk["blocks"]):
            size = len(block)
            total += size
            parts = rows.get(w)
            if parts is None:
                parts = rows[w] = []
                counts[w] = 0
            parts.append(start)
            parts.append(small[size] if size < 128 else _varint(size))
            parts.append(block)
            counts[w] += (size - 1) // (12 if block[0] else 6)
        self.bytes += total

    @property
    def due(self):
        return (self.bytes >= FLUSH_BYTES or len(self.files) >= FLUSH_FILES
                or time.monotonic() - self.started >= FLUSH_SECONDS)


class IndexDB:
    def __init__(self, path: str, ensure_schema: bool = True):
        """ensure_schema=False: חיבור קריאה בלבד וקל לתהליכוני חיפוש (בלי יצירת טבלאות/מיגרציה)."""
        self.path = path
        self._vocab = None
        self._new_words = []            # מילים חדשות שעוד לא נכתבו (נכתבות יחד עם המקטע)
        self._batch = None              # בזמן update: המסמכים שנקראו ועוד לא נכתבו
        self.conn = sqlite3.connect(path, timeout=30)
        c = self.conn
        if not ensure_schema:
            try:
                c.execute("PRAGMA cache_size=-32768")
                c.execute("PRAGMA temp_store=MEMORY")
                c.execute("PRAGMA query_only=ON")
                c.execute("SELECT count(*) FROM sqlite_master").fetchone()     # קובץ שאינו מסד נתונים נכשל כאן
            except sqlite3.Error:
                c.close()               # אחרת הקובץ נשאר פתוח (ב-Windows אי אפשר אז למחוק או להחליף אותו)
                raise
            return
        fresh = c.execute("SELECT count(*) FROM sqlite_master").fetchall()[0][0] == 0
        if fresh:
            c.execute("PRAGMA auto_vacuum=INCREMENTAL")     # לפני הטבלה הראשונה: מקום שהתפנה יוכל לחזור לדיסק
        c.execute("PRAGMA journal_mode=WAL")
        c.execute("PRAGMA synchronous=NORMAL")
        c.execute("PRAGMA cache_size=-65536")
        c.execute("PRAGMA temp_store=MEMORY")
        c.execute("PRAGMA journal_size_limit=16777216")     # קובץ ה-wal לא נשאר גדול אחרי בנייה
        c.execute("CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY, value TEXT)")
        row = c.execute("SELECT value FROM meta WHERE key='index_version'").fetchall()
        if not row or row[0][0] != INDEX_VERSION:
            # מפה במבנה של גרסה קודמת: הטבלאות שלה נמחקות (האוספים נשארים) והמסמכים ייקראו מחדש.
            # הקובץ מתכווץ מיד – לא נשאר בגודל של המפה הישנה.
            for t in INDEX_TABLES:
                c.execute(f"DROP TABLE IF EXISTS {t}")
            c.commit()
            if not fresh:
                try:
                    c.execute("PRAGMA auto_vacuum=INCREMENTAL")
                    c.execute("VACUUM")
                    c.execute("PRAGMA wal_checkpoint(TRUNCATE)").fetchall()
                except sqlite3.Error:
                    pass
        c.executescript(SCHEMA)
        cols = {r[1] for r in c.execute("PRAGMA table_info(baskets)")}
        if "doc_count" not in cols:  # מסד נתונים מגרסה קודמת
            c.execute("ALTER TABLE baskets ADD COLUMN doc_count INTEGER DEFAULT 0")
        c.execute("INSERT OR REPLACE INTO meta VALUES('index_version', ?)", (INDEX_VERSION,))
        c.commit()

    def close(self):
        self.conn.close()

    @contextmanager
    def reading(self):
        """כמה שאילתות שרואות את אותו מצב של המפה (תמונת מצב אחת), גם אם באמצע תהליכון אחר כותב מקטע חדש
        או מאחד מקטעים – כך חיפוש אף פעם לא רואה מקטע פעמיים, או חצי ממנו."""
        if self.conn.in_transaction:
            yield
            return
        self.conn.execute("BEGIN")
        try:
            yield
        finally:
            if self.conn.in_transaction:
                self.conn.rollback()

    # ---------- אוספים ----------
    def baskets(self):
        """[(מזהה, שם, מספר_מסמכים)]"""
        return self.conn.execute("SELECT id, name, doc_count FROM baskets ORDER BY id").fetchall()

    def set_basket_counts(self, counts):
        with self.conn:
            self.conn.executemany("UPDATE baskets SET doc_count=? WHERE id=?",
                                  [(c, bid) for bid, c in counts.items()])

    def set_excluded(self, basket_id: int, path: str, excluded: bool):
        """מחריג מסמך או תת-תיקייה מתוך תיקייה שבאוסף (או מחזיר אותם).
        החזרה של תיקייה מחזירה גם את כל מה שהוחרג בתוכה."""
        path = os.path.abspath(path)
        with self.conn:
            if excluded:
                self.conn.execute("INSERT OR IGNORE INTO basket_items VALUES(?,?,'exclude')", (basket_id, path))
            else:
                prefix = path.rstrip("\\/") + os.sep
                rows = self.conn.execute(
                    "SELECT path FROM basket_items WHERE basket_id=? AND kind='exclude'", (basket_id,)).fetchall()
                gone = [p for (p,) in rows
                        if os.path.normcase(p) == os.path.normcase(path)
                        or os.path.normcase(p).startswith(os.path.normcase(prefix))]
                self.conn.executemany("DELETE FROM basket_items WHERE basket_id=? AND path=? AND kind='exclude'",
                                      [(basket_id, p) for p in gone])

    def create_basket(self, name: str) -> int:
        with self.conn:
            return self.conn.execute("INSERT INTO baskets(name) VALUES(?)", (name,)).lastrowid

    def rename_basket(self, basket_id: int, name: str):
        with self.conn:
            self.conn.execute("UPDATE baskets SET name=? WHERE id=?", (name, basket_id))

    def delete_basket(self, basket_id: int):
        with self.conn:
            self.conn.execute("DELETE FROM basket_items WHERE basket_id=?", (basket_id,))
            self.conn.execute("DELETE FROM baskets WHERE id=?", (basket_id,))

    def basket_items(self, basket_id: int):
        return self.conn.execute(
            "SELECT path, kind FROM basket_items WHERE basket_id=? ORDER BY kind DESC, path",
            (basket_id,)).fetchall()

    def add_basket_items(self, basket_id: int, items):
        with self.conn:
            self.conn.executemany("INSERT OR REPLACE INTO basket_items VALUES(?,?,?)",
                                  [(basket_id, os.path.abspath(p), k) for p, k in items])

    def remove_basket_items(self, basket_id: int, paths):
        """הסרת פריטים מהאוסף (וגם ההחרגות שהיו בתוך תיקייה שהוסרה)."""
        with self.conn:
            self.conn.executemany("DELETE FROM basket_items WHERE basket_id=? AND path=?",
                                  [(basket_id, p) for p in paths])
            rows = self.conn.execute("SELECT path FROM basket_items WHERE basket_id=? AND kind='exclude'",
                                     (basket_id,)).fetchall()
            prefixes = [_key(p).rstrip("\\/") + os.sep for p in paths]
            self.conn.executemany(
                "DELETE FROM basket_items WHERE basket_id=? AND path=? AND kind='exclude'",
                [(basket_id, p) for (p,) in rows if any(_key(p).startswith(x) for x in prefixes)])

    # ---------- מצב קבצים ----------
    def file_rows(self, paths):
        """path → (id, mtime, size, status, message)"""
        out = {}
        q = "SELECT path, id, mtime, size, status, message FROM files WHERE path IN ({})"
        for i in range(0, len(paths), 500):
            chunk = paths[i:i + 500]
            for row in self.conn.execute(q.format(",".join("?" * len(chunk))), chunk):
                out[row[0]] = row[1:]
        return out

    def stale_files(self, paths, known=None):
        """המסמכים שלא נקראו או שהשתנו מאז. known: נתיב → (mtime, size) מרשימת התיקייה – מסמך שלפיה
        לא השתנה לא נבדק שוב; אם נראה שהשתנה – בודקים את הקובץ עצמו."""
        rows = self.file_rows(paths)
        stale = []
        for p in paths:
            r = rows.get(p)
            if r is not None and known:
                k = known.get(p)
                if k is not None and r[1] == k[0] and r[2] == k[1]:
                    continue
            try:
                st = os.stat(p)
            except OSError:
                continue
            if r is None or r[1] != st.st_mtime or r[2] != st.st_size:
                stale.append(p)
        return stale

    def deferrable(self, paths):
        """מתוך מסמכים שהשתנו: אלו שפתוחים עכשיו לעריכה וכבר יש להם גרסה קודמת במפה – את אלו לא קוראים
        ברקע בכל פעם ש-Word שומר אותם, אלא רק כשמחפשים בהם (וכשהם נסגרים)."""
        rows = self.file_rows(paths)
        return [p for p in paths if p in rows and rows[p][3] == "ok" and open_for_editing(p)]

    def file_ids(self, paths):
        rows = self.file_rows(paths)
        return {rows[p][0]: p for p in paths if p in rows and rows[p][3] == "ok"}

    def file_paras(self, file_id: int):
        row = self.conn.execute("SELECT data FROM texts WHERE file_id=?", (file_id,)).fetchone()
        return json.loads(zlib.decompress(row[0])) if row else []

    def file_version(self, file_id: int):
        """מה שמזהה את הגרסה של המסמך שנקראה למפה (זמן השינוי, הגודל ומספר הפסקאות), או None אם אינו במפה.
        מטמון הטקסט משווה לזה – כך מסמך שנקרא מחדש (כאן או בתוכנה אחרת שפתוחה על אותה מפה) לא מוצג
        מהטקסט הישן."""
        row = self.conn.execute("SELECT mtime, size, n_paras FROM files WHERE id=?", (file_id,)).fetchone()
        return tuple(row) if row else None

    def disk_bytes(self):
        """כמה מקום המפה תופסת בדיסק (כולל קובץ ה-wal)."""
        total = 0
        for name in (self.path, self.path + "-wal"):
            try:
                total += os.path.getsize(name)
            except OSError:
                pass
        return total

    def stats(self):
        c = self.conn
        return {
            "files": c.execute("SELECT count(*) FROM files WHERE status='ok'").fetchone()[0],
            "words": c.execute("SELECT count(*) FROM vocab").fetchone()[0],
            "size_mb": self.disk_bytes() / 1e6,
            "segments": c.execute("SELECT count(*) FROM segments WHERE state=?", (SEG_ACTIVE,)).fetchone()[0],
        }

    # ---------- אוצר מילים ----------
    def vocab_version(self):
        return self.conn.execute("SELECT coalesce(max(id), 0) FROM vocab").fetchone()[0]

    def load_vocab(self):
        return self.conn.execute("SELECT id, word FROM vocab ORDER BY id").fetchall()

    def _word_ids(self, words):
        """מזהים למילים; מילים חדשות מקבלות מזהה ונכתבות לדיסק יחד עם המקטע (_write)."""
        if self._vocab is None:
            self._vocab = {w: i for i, w in self.conn.execute("SELECT id, word FROM vocab")}
            self._next_id = max(self._vocab.values(), default=0) + 1
            self._new_words = []
        vocab, new = self._vocab, self._new_words
        ids = []
        for w in words:
            wid = vocab.get(w)
            if wid is None:
                wid = vocab[w] = self._next_id
                self._next_id += 1
                new.append((wid, w))
            ids.append(wid)
        return ids

    # ---------- שליפה ----------
    def _active_segments(self):
        """{מקטע: מזהה הבסיס שלו} – המקטעים שמחפשים בהם."""
        return dict(self.conn.execute("SELECT id, base FROM segments WHERE state=?", (SEG_ACTIVE,)))

    def postings_size(self, word_ids):
        """אומדן עלות לשליפת המילים: כמה מופעים יש להן (בלי לקרוא אותם). משמש גם לדירוג – מילה נדירה
        שוקלת יותר ממילה נפוצה – ולכן נספרים המופעים עצמם ולא הגודל הדחוס שלהם בדיסק."""
        segs = ",".join(str(seg) for seg in self._active_segments())
        if not segs:
            return 0
        total = 0
        for i in range(0, len(word_ids), 400):
            chunk = word_ids[i:i + 400]
            q = (f"SELECT sum(n) FROM postings WHERE seg IN ({segs}) "
                 f"AND word_id IN ({','.join('?' * len(chunk))})")
            total += self.conn.execute(q, chunk).fetchone()[0] or 0
        return total * 8                # כמו שהמופעים תופסים כשהם נשלפים: שני מספרים של 4 בתים לכל מופע

    def postings(self, word_ids, file_ids):
        """מחזיר (מזהה_מילה, מזהה_קובץ, array[פסקה, מיקום, ...]) לקבצי האוסף בלבד.
        מופעים של מסמך שכבר אינו במפה (נקרא מחדש או הוסר) נשארים במקטע עד התחזוקה – כאן מדלגים עליהם."""
        bases = self._active_segments()
        if not bases:
            return
        segs = ",".join(str(seg) for seg in bases)
        for i in range(0, len(word_ids), 400):
            chunk = word_ids[i:i + 400]
            q = (f"SELECT seg, word_id, data FROM postings WHERE seg IN ({segs}) "
                 f"AND word_id IN ({','.join('?' * len(chunk))})")
            for seg, wid, data in self.conn.execute(q, chunk):
                seg_base = bases[seg]
                for first, block in _blocks(data):
                    a = decode_block(block)
                    first += seg_base
                    for k, at, end in _documents(a):
                        if first + k in file_ids:
                            yield wid, first + k, _pairs(a, at, end)

    # ---------- כתיבה ----------
    def store(self, res: dict):
        """מסמך אחד שכבר נקרא: res["words"] = {מילה: בתים של זוגות (פסקה, מיקום)}. נכתב מיד, כמקטע משלו
        (בלי commit – כמו שאר הכתיבות הבודדות, זה באחריות הקורא)."""
        row = {key: res[key] for key in ("path", "mtime", "size", "paras", "n_paras", "status", "message")}
        batch = _Batch()
        batch.add(make_chunk([(row, res.get("words"))]))        # {מילה: בתים של זוגות}
        self._write(batch)

    def _write(self, batch):
        """כותב את הגושים שנצברו כמקטע חדש: שורות הקבצים והטקסטים, המילים החדשות, ושורה אחת לכל מילה – רצף
        הגושים שלה. הכל בעסקה אחת של הקורא (flush עושה commit)."""
        c = self.conn
        if not batch.files:
            return
        now = time.time()
        seg = c.execute("INSERT INTO segments(state) VALUES(?)", (SEG_BUILDING,)).lastrowid
        base, ok = None, 0
        for k, f in enumerate(batch.files):
            old = c.execute("SELECT id FROM files WHERE path=?", (f["path"],)).fetchone()
            if old:                                  # הגרסה הקודמת: נמחקת מכאן; המופעים שלה במקטע הישן – פסולת
                c.execute("DELETE FROM files WHERE id=?", old)
                c.execute("DELETE FROM texts WHERE file_id=?", old)
            good = f["status"] == "ok"
            fid = c.execute(
                "INSERT INTO files(path, mtime, size, status, message, n_paras, seg, seen) VALUES(?,?,?,?,?,?,?,?)",
                (f["path"], f["mtime"], f["size"], f["status"], f["message"], f["n_paras"], seg if good else 0, now)
            ).lastrowid
            if base is None:
                base = fid
            elif fid != base + k:                    # המזהים ניתנים ברצף בתוך עסקה אחת; המקטע נשען על זה
                raise sqlite3.IntegrityError("file ids are not consecutive")
            if f["paras"]:
                c.execute("INSERT INTO texts VALUES(?,?)", (fid, f["paras"]))
            ok += good
        if not batch.rows:
            c.execute("DELETE FROM segments WHERE id=?", (seg,))
            if self._new_words:
                c.executemany("INSERT INTO vocab(id, word) VALUES(?,?)", self._new_words)
                self._new_words = []
            return
        names = list(batch.rows)
        wids = self._word_ids(names)
        if self._new_words:
            c.executemany("INSERT INTO vocab(id, word) VALUES(?,?)", self._new_words)
            self._new_words = []
        rows, counts = batch.rows, batch.counts
        size = 0

        def lines():
            nonlocal size
            for wid, name in sorted(zip(wids, names)):
                data = pack_row(rows[name])
                size += len(data)
                yield seg, wid, counts[name], data

        c.executemany("INSERT INTO postings VALUES(?,?,?,?)", lines())
        c.execute("UPDATE segments SET state=?, base=?, files=?, bytes=? WHERE id=?", (SEG_ACTIVE, base, ok, size, seg))

    def flush(self):
        """כותב לדיסק את מה שנצבר ב-update (עסקה אחת קצרה)."""
        batch = self._batch
        if batch is None or not batch.files:
            return
        self._batch = _Batch()
        try:
            with self.conn:
                self._write(batch)
        except BaseException:
            self._vocab = None          # ייתכן שמילים חדשות לא נכתבו – אוצר המילים ייטען מחדש מהדיסק
            self._new_words = []
            raise

    def remove_files(self, file_ids):
        """מוציא מסמכים מהמפה. המופעים שלהם נשארים במקטעים עד התחזוקה (החיפוש מתעלם מהם)."""
        ids = [(fid,) for fid in file_ids]
        with self.conn:
            self.conn.executemany("DELETE FROM files WHERE id=?", ids)
            self.conn.executemany("DELETE FROM texts WHERE file_id=?", ids)
        return len(ids)

    def purge_missing(self):
        """מוציא מהמפה מסמכים שהקובץ שלהם כבר לא קיים בדיסק."""
        gone = [fid for fid, path in self.conn.execute("SELECT id, path FROM files") if not os.path.exists(path)]
        return self.remove_files(gone) if gone else 0

    def mark_seen(self, paths, now=None):
        """המסמכים האלה נמצאים עכשיו באוספים. נרשם לכל היותר פעם ביום לכל מסמך (כדי לא לכתוב בכל סריקה)."""
        now = time.time() if now is None else now
        day_ago = now - 86400
        with self.conn:
            for i in range(0, len(paths), 500):
                chunk = paths[i:i + 500]
                self.conn.execute(
                    f"UPDATE files SET seen=? WHERE seen<? AND path IN ({','.join('?' * len(chunk))})",
                    [now, day_ago] + chunk)

    def purge_unseen(self, days=KEEP_UNSEEN_DAYS, now=None):
        """מוציא מהמפה מסמכים שלא היו באף אוסף כבר days ימים: קובץ שנמחק, או תיקייה שהוסרה מהאוסף.
        לא מיד – כונן חיצוני או תיקיית רשת שמנותקים זמנית לא ייקראו מחדש מההתחלה כשיחזרו."""
        now = time.time() if now is None else now
        gone = [fid for (fid,) in self.conn.execute("SELECT id FROM files WHERE seen<?", (now - days * 86400,))]
        return self.remove_files(gone) if gone else 0

    # ---------- תחזוקה: מעט מקטעים, בלי פסולת, ובלי מקום ריק בקובץ ----------
    def _drop_segment(self, seg, cancelled=None):
        """מוחק מקטע, בצעדים קצרים (כדי לא להחזיק כתיבה ארוכה). מקטע במצב 'נמחק' כבר לא נראה בחיפוש."""
        c = self.conn
        with c:
            c.execute("UPDATE segments SET state=? WHERE id=?", (SEG_DELETING, seg))
        while True:
            row = c.execute("SELECT min(word_id) FROM postings WHERE seg=?", (seg,)).fetchone()
            if row[0] is None:
                break
            if cancelled and cancelled():
                return False
            with c:
                c.execute("DELETE FROM postings WHERE seg=? AND word_id<?", (seg, row[0] + 4 * MERGE_WINDOW))
        with c:
            c.execute("DELETE FROM segments WHERE id=?", (seg,))
        return True

    def _merge(self, segs, cancelled=None):
        """כותב כמה מקטעים מחדש כמקטע אחד, בלי המופעים של מסמכים שכבר אינם במפה. נעשה בצעדים קצרים;
        המקטע החדש נכנס לשימוש (והישנים יוצאים) בעסקה אחת בסוף – חיפוש רואה או את הישנים או את החדש.
        מקטע שכל מסמכיו עדיין במפה מועתק גוש-גוש כפי שהוא; רק במקטע שיש בו פסולת הגושים נפתחים ומסוננים."""
        c = self.conn
        in_segs = ",".join(str(int(x)) for x in segs)
        info = {seg: (base, files) for seg, base, files in c.execute(
            f"SELECT id, base, files FROM segments WHERE id IN ({in_segs})")}
        segs = sorted(info, key=lambda seg: info[seg][0])
        in_segs = ",".join(str(x) for x in segs)
        alive, live = set(), {}
        for fid, seg in c.execute(f"SELECT id, seg FROM files WHERE status='ok' AND seg IN ({in_segs})"):
            alive.add(fid)
            live[seg] = live.get(seg, 0) + 1
        if not alive:
            return all(self._drop_segment(seg, cancelled) for seg in segs)
        clean = {seg for seg in segs if live.get(seg, 0) == info[seg][1]}       # בלי פסולת – מועתק כמו שהוא
        # הבסיס של המקטע החדש: הקטן מבין הבסיסים הישנים. כל גוש שומר על המקום המוחלט של המסמך הראשון שלו
        # (המספרים הסידוריים שבתוכו לא משתנים), ולכן הוא צריך להיות אחרי הבסיס – גם אם המסמך הראשון עצמו נמחק.
        base = min(info[seg][0] for seg in segs)
        with c:
            new = c.execute("INSERT INTO segments(state, base) VALUES(?,?)", (SEG_BUILDING, base)).lastrowid
        top = c.execute(f"SELECT max(word_id) FROM postings WHERE seg IN ({in_segs})").fetchone()[0] or 0
        size, lo = 0, 0
        while lo <= top:
            if cancelled and cancelled():
                self._drop_segment(new)
                return False
            hi = lo + MERGE_WINDOW
            rows = c.execute(
                f"SELECT word_id, seg, n, data FROM postings WHERE seg IN ({in_segs}) AND word_id>=? AND word_id<?",
                (lo, hi)).fetchall()
            lo = hi
            if not rows:
                continue
            by_word = {}
            for wid, seg, count, data in rows:
                by_word.setdefault(wid, []).append((info[seg][0], seg, count, data))
            out = []
            for wid in sorted(by_word):
                parts, total = [], 0
                for seg_base, seg, count, data in sorted(by_word[wid]):
                    shift = seg_base - base
                    for first, block in _blocks(data):
                        if seg not in clean:             # יש במקטע פסולת: רק המסמכים שעדיין במפה
                            a = decode_block(block)
                            kept = array(a.typecode)
                            for k, at, end in _documents(a):
                                if seg_base + first + k in alive:
                                    kept.extend(a[3 * at:3 * end])
                            if not kept:
                                continue
                            block = (b"\x01" if a.typecode == "I" else b"\x00") + kept.tobytes()
                            total += len(kept) // 3
                        parts.append(_varint(first + shift))
                        parts.append(_varint(len(block)))
                        parts.append(block)
                    if seg in clean:
                        total += count
                if parts:
                    data = pack_row(parts)
                    size += len(data)
                    out.append((new, wid, total, data))
            if out:
                with c:
                    c.executemany("INSERT INTO postings VALUES(?,?,?,?)", out)
        with c:
            c.execute("UPDATE segments SET state=?, files=?, bytes=? WHERE id=?", (SEG_ACTIVE, len(alive), size, new))
            c.execute(f"UPDATE files SET seg=? WHERE seg IN ({in_segs})", (new,))
            c.execute(f"UPDATE segments SET state=? WHERE id IN ({in_segs})", (SEG_DELETING,))
        for seg in segs:
            if not self._drop_segment(seg, cancelled):
                return False
        return True

    def maintain(self, cancelled=None, max_segments=MAX_SEGMENTS):
        """תחזוקה אחרי עדכון (זולה כשאין מה לעשות): מקטעים שכל מסמכיהם הוחלפו נמחקים; מקטעים שיותר משליש
        ממסמכיהם הוחלפו, והקטנים ביותר כשיש יותר מדי מקטעים – נכתבים מחדש כמקטע אחד; ומקום שהתפנה חוזר לדיסק.
        מחזיר מה נעשה: {"dropped": n, "merged": n, "freed_mb": x}."""
        c = self.conn
        done = {"dropped": 0, "merged": 0, "freed_mb": 0.0}
        before = self.disk_bytes()
        for (seg,) in c.execute("SELECT id FROM segments WHERE state!=?", (SEG_ACTIVE,)).fetchall():
            if not self._drop_segment(seg, cancelled):      # שאריות של ריצה שנקטעה
                return done
        live = dict(c.execute("SELECT seg, count(*) FROM files WHERE status='ok' AND seg>0 GROUP BY seg"))
        segs = c.execute("SELECT id, files, bytes FROM segments WHERE state=?", (SEG_ACTIVE,)).fetchall()
        keep = []
        for seg, files, size in segs:
            if live.get(seg, 0) == 0:
                if not self._drop_segment(seg, cancelled):
                    return done
                done["dropped"] += 1
            else:
                keep.append((size, seg, files))
        # יותר משליש מהמסמכים של המקטע כבר אינם: כותבים מחדש רק את מה שנשאר (כך הפסולת במפה מוגבלת)
        stale = [seg for size, seg, files in keep if live[seg] * 3 < files * 2]
        rest = sorted(x for x in keep if x[1] not in stale)                 # מהקטן לגדול
        merge = list(stale)
        # יותר מדי מקטעים: הקטנים ביותר מתאחדים (עם אלה שנכתבים מחדש ממילא)
        extra = len(rest) + (1 if stale else 0) - max_segments
        if extra > 0:
            merge += [seg for size, seg, files in rest[:extra + max_segments // 2]]
        if stale or len(merge) > 1:
            if not self._merge(merge, cancelled):
                return done
            done["merged"] = len(merge)
        self._release_space(cancelled)
        done["freed_mb"] = round(max(0, before - self.disk_bytes()) / 1e6, 1)
        return done

    def _release_space(self, cancelled=None):
        """מחזיר לדיסק דפים ריקים שבקובץ (אם יש הרבה), ומקצר את קובץ ה-wal."""
        c = self.conn
        try:
            page = c.execute("PRAGMA page_size").fetchone()[0]
            free = c.execute("PRAGMA freelist_count").fetchone()[0]
            total = c.execute("PRAGMA page_count").fetchone()[0]
            if free * page >= RELEASE_MIN_BYTES and free * 20 >= total:
                while free > 0 and not (cancelled and cancelled()):
                    c.execute("PRAGMA incremental_vacuum(4000)").fetchall()
                    c.commit()
                    left = c.execute("PRAGMA freelist_count").fetchone()[0]
                    if left >= free:
                        break
                    free = left
            if not c.in_transaction:
                c.execute("PRAGMA busy_timeout=500")        # חיפוש שרץ עכשיו לא מעכב את הסריקה – בפעם הבאה
                try:
                    c.execute("PRAGMA wal_checkpoint(TRUNCATE)").fetchall()
                finally:
                    c.execute("PRAGMA busy_timeout=30000")
        except sqlite3.Error:
            pass

    # ---------- עדכון ----------
    def update(self, paths, progress=None, cancelled=None, workers=None, maintain=True):
        """מאנדקס את הקבצים שנתנו (בדרך כלל רק אלו שהשתנו). מסמך שנכשל, תהליך קריאה שקרס או מסמך שנתקע
        לא עוצרים את השאר. maintain=False – בלי התחזוקה שבסוף (עדכון קטן לפני חיפוש)."""
        total = len(paths)
        done = 0
        doc_paths = [p for p in paths if os.path.splitext(p)[1].lower() in DOC_EXTS]
        docx_paths = [p for p in paths if os.path.splitext(p)[1].lower() not in DOC_EXTS]
        self._batch = _Batch()

        def handle(chunk):
            nonlocal done
            self._batch.add(chunk)
            if self._batch.due:
                self.flush()
            done += chunk.get("missing", 0)
            for f in chunk["files"]:
                done += 1
                if progress:
                    progress(done, total, f["path"])
            if not chunk["files"] and progress:
                progress(done, total, "")

        try:
            if len(docx_paths) > 8:
                self._read_in_processes(docx_paths, handle, cancelled, workers)
            else:
                for p in docx_paths:
                    if cancelled and cancelled():
                        break
                    handle(process_chunk([p]))
            if doc_paths and not (cancelled and cancelled()):
                self._update_doc_files(doc_paths, handle, cancelled)
        finally:
            try:
                self.flush()
            finally:
                self._batch = None
        if maintain and not (cancelled and cancelled()):
            self.maintain(cancelled)
        return done

    def _read_in_processes(self, paths, handle, cancelled, workers=None):
        """קורא את המסמכים בתהליכים נפרדים, קבוצה-קבוצה, ומעביר כל גוש ל-handle לפי הסדר.

        תהליך קריאה שקורס (קובץ שמפיל את ספריית ה-PDF, חוסר זיכרון) שובר את כל הקבוצות שבקריאה: המסמכים
        שלהן נקראים שוב, אחד-אחד, וזה שמפיל את התהליך מסומן כשגיאה – והשאר ממשיכים כרגיל.
        קבוצה שהקריאה שלה נתקעת (יותר מ-FILE_TIMEOUT שניות) – התהליכים נעצרים, והמסמכים שלה נקראים אחד-אחד;
        מסמך בודד שנתקע מסומן כשגיאה."""
        width = workers or default_workers()
        queue = deque(_chunks(paths))                # קבוצות של נתיבים
        careful = 0                                  # כמה מהמסמכים הבאים נקראים אחד-אחד (אחרי קריסה / תקיעה)
        while queue:
            if cancelled and cancelled():
                return
            solo = careful > 0
            pool = ProcessPoolExecutor(max_workers=1 if solo else width, mp_context=_PROCESSES,
                                       initializer=_lower_priority)
            flight = deque()                         # (קבוצה, עתיד) – לפי סדר השליחה
            broken = False
            try:
                while (queue or flight) and not broken:
                    while queue and len(flight) < (1 if solo else width * 2):
                        group = queue.popleft()
                        if solo and len(group) > 1:  # אחד-אחד
                            queue.extendleft([p] for p in reversed(group[1:]))
                            group = group[:1]
                        flight.append((group, pool.submit(process_chunk, group)))
                    group, future = flight.popleft()
                    try:
                        chunk = future.result(timeout=FILE_TIMEOUT)
                    except (BrokenProcessPool, FutureTimeout) as e:
                        broken = True
                        if len(group) > 1 or not solo and isinstance(e, BrokenProcessPool):
                            # לא ידוע איזה מסמך אשם – כל מה שהיה בקריאה נקרא שוב, אחד-אחד
                            flight.appendleft((group, future))
                            careful = sum(len(g) for g, _ in flight)
                            continue
                        chunk = _failed_chunk(group, "קריאת המסמך נכשלה (תהליך הקריאה נסגר)"
                                              if isinstance(e, BrokenProcessPool)
                                              else f"קריאת המסמך נמשכה יותר מ-{FILE_TIMEOUT // 60} דקות")
                    except Exception as e:
                        chunk = _failed_chunk(group, f"{type(e).__name__}: {e}")
                    handle(chunk)
                    if solo:
                        careful -= len(group)
                        if careful <= 0:
                            break                    # חוזרים לקריאה רגילה, בכמה תהליכים
                    if cancelled and cancelled():
                        queue.clear()
                        broken = True
            finally:
                for group, _ in reversed(flight):    # מה שנשלח ועוד לא התקבל – ייקרא שוב
                    queue.appendleft(group)
                if broken or flight:
                    _kill(pool)
                else:
                    pool.shutdown(wait=True)

    def _update_doc_files(self, paths, handle, cancelled):
        word = None
        if doc_support_available():
            try:
                import pythoncom
                import win32com.client
                pythoncom.CoInitialize()
                word = win32com.client.DispatchEx("Word.Application")
                word.Visible = False
                word.DisplayAlerts = 0
            except Exception:
                word = None
        try:
            for p in paths:
                if cancelled and cancelled():
                    return
                res, paras = read_document(p)
                if res is None:                      # הקובץ כבר לא קיים
                    handle({"files": [], "words": [], "blocks": [], "missing": 1})
                    continue
                if word is not None and res["mtime"] >= 0:
                    try:
                        paras = extract_doc_com(p, word)
                        res["paras"], res["n_paras"] = pack_paras(paras), len(paras)
                        res["status"], res["message"] = "ok", ""
                    except Exception as e:
                        res["status"], res["message"] = "error", str(e)
                handle(make_chunk([(res, paras)]))
        finally:
            if word is not None:
                try:
                    word.Quit()
                except Exception:
                    pass
