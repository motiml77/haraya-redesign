"""מפת החיפוש של התוכנה (index.py): מקטעים, פסולת ותחזוקה, עמידות בקבצים בעייתיים, ומעבר מגרסה קודמת."""

import os
import sqlite3
import sys
import tempfile
import time
import unittest
from unittest import mock

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

from hebsearch import index as ix  # noqa: E402
from hebsearch.index import IndexDB, resolve_basket  # noqa: E402
from hebsearch.search import Searcher, SearchOptions  # noqa: E402

from docx_builder import build_docx  # noqa: E402


class Base(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.dir = os.path.join(self.tmp.name, "אוסף")
        os.makedirs(self.dir)
        self.db_path = os.path.join(self.tmp.name, "i.sqlite3")
        self.db = IndexDB(self.db_path)
        self.addCleanup(self.db.close)
        self._clock = 0

    def write(self, name, paras):
        path = os.path.join(self.dir, name)
        build_docx(path, paras)
        self._clock += 10                                   # זמן שינוי שונה בכל כתיבה (גם באותה שנייה)
        t = time.time() + self._clock
        os.utime(path, (t, t))
        return path

    def files(self):
        return resolve_basket([(self.dir, "folder")])[1]

    def scan(self, **kw):
        files = self.files()
        stale = self.db.stale_files(files)
        self.db.update(stale, **kw)
        return files

    def found(self, query, files=None, **opts):
        files = self.files() if files is None else files
        res = Searcher(self.db, 8).search(query, self.db.file_ids(files), SearchOptions(**opts))
        return sorted(os.path.basename(h.path) for h in res.hits)

    def segments(self):
        return self.db.conn.execute("SELECT count(*) FROM segments WHERE state=1").fetchone()[0]

    def rows(self, table):
        return self.db.conn.execute(f"SELECT count(*) FROM {table}").fetchone()[0]


class EncodingTest(unittest.TestCase):
    def test_blocks_round_trip_small_and_large_numbers(self):
        """שלשות (מסמך, פסקה, מיקום): ב-16 סיביות כשאפשר, ב-32 כשיש מספר גדול – ואותם מספרים חוזרים."""
        small = [0, 1, 2, 0, 1, 5, 3, 0, 0, 3, 7, 9]
        big = [0, 70000, 2, 1, 5, 100000]
        for triples in (small, big):
            block = ix.encode_block(triples)
            self.assertEqual(block[0], 0 if triples is small else 1)
            a = ix.decode_block(block)
            self.assertEqual(list(a), triples)
        a = ix.decode_block(ix.encode_block(small))
        self.assertEqual([(k, list(ix._pairs(a, at, end))) for k, at, end in ix._documents(a)],
                         [(0, [1, 2, 1, 5]), (3, [0, 0, 7, 9])])

    def test_row_of_blocks(self):
        parts = []
        for first, triples in ((0, [0, 1, 1]), (64, [2, 3, 4] * 40), (300, [1, 70000, 0])):
            block = ix.encode_block(triples)
            parts += [ix._varint(first), ix._varint(len(block)), block]
        row = ix.pack_row(parts)
        self.assertEqual(row[0], 1)                                           # שורה ארוכה – דחוסה
        got = [(first, list(ix.decode_block(block))) for first, block in ix._blocks(row)]
        self.assertEqual(got, [(0, [0, 1, 1]), (64, [2, 3, 4] * 40), (300, [1, 70000, 0])])
        short = ix.pack_row(parts[:3])
        self.assertEqual((short[0], [f for f, _ in ix._blocks(short)]), (0, [0]))

    def test_document_given_as_ready_words(self):
        """מסמך שהמילים שלו כבר נאספו (כך התוסף ל-Word שולח): אותה תוצאה כמו מסמך שנקרא מקובץ."""
        db = IndexDB(":memory:")
        self.addCleanup(db.close)
        paras = [["שלום עולם", 0, 0, 0, []], ["עולם גדול ועולם קטן", 0, 0, 0, []]]
        db.store({"path": "doc", "mtime": 0, "size": 0, "paras": ix.pack_paras(paras), "n_paras": 2,
                  "words": ix.word_postings(paras), "status": "ok", "message": ""})
        ids = db.file_ids(["doc"])
        vocab = {w: i for i, w in db.load_vocab()}
        got = {wid: list(arr) for wid, fid, arr in db.postings(list(vocab.values()), set(ids))}
        self.assertEqual(got[vocab["עולמ"]], [0, 1, 1, 0])
        self.assertEqual(got[vocab["ועולמ"]], [1, 2])
        self.assertEqual(db.postings_size([vocab["עולמ"]]), 2 * 8)


class SegmentsTest(Base):
    def test_changed_document_gets_a_new_segment_and_the_old_one_is_ignored(self):
        self.write("a.docx", ["כאן המילה אבטיח", "ועוד פסקה"])
        self.write("b.docx", ["כאן המילה תפוז"])
        self.scan()
        self.assertEqual((self.segments(), self.found("אבטיח")), (1, ["a.docx"]))
        self.write("a.docx", ["עכשיו המילה מלפפון"])
        self.scan(maintain=False)
        self.assertEqual(self.segments(), 2)                    # הגרסה הישנה עדיין במקטע הראשון – כפסולת
        self.assertEqual(self.found("אבטיח"), [])
        self.assertEqual(self.found("מלפפון"), ["a.docx"])
        self.assertEqual(self.found("תפוז"), ["b.docx"])
        self.assertEqual(self.rows("files"), 2)

    def test_maintenance_drops_empty_segments_and_rewrites_mostly_dead_ones(self):
        for i in range(4):
            self.write(f"d{i}.docx", [f"מסמך {i} עם המילה משותפת", f"ייחודית{i}"])
        self.scan()
        for i in range(3):                                      # רוב המקטע הראשון מוחלף (יותר משליש)
            self.write(f"d{i}.docx", [f"גרסה חדשה {i} עם המילה משותפת"])
        self.scan(maintain=False)
        before = self.rows("postings")
        done = self.db.maintain()
        self.assertEqual(done["merged"], 1)                     # המקטע הראשון נכתב מחדש, רק עם מה שנשאר בו
        self.assertEqual(self.segments(), 2)
        self.assertLess(self.rows("postings"), before)
        self.assertEqual(self.found("משותפת"), ["d0.docx", "d1.docx", "d2.docx", "d3.docx"])
        self.assertEqual(self.found("ייחודית3"), ["d3.docx"])
        self.assertEqual(self.found("ייחודית1"), [])
        # מסמך שהוחלף שוב ושוב: המקטעים שהתרוקנו נמחקים, והמפה לא גדלה
        self.write("solo.docx", ["מסמך בודד"])
        self.scan()
        count = self.segments()
        for i in range(6):
            self.write("solo.docx", [f"מסמך בודד גרסה {i} ונוסח{i}"])
            self.scan()
        self.assertEqual(self.segments(), count)
        self.assertEqual(self.found("נוסח5"), ["solo.docx"])
        self.assertEqual(self.found("נוסח2"), [])
        self.assertEqual(self.rows("segments"), self.segments())      # בלי שאריות של מקטעים שנמחקו

    def test_many_small_segments_are_merged_and_results_stay_the_same(self):
        names = []
        for i in range(12):
            names.append(f"m{i:02d}.docx")
            self.write(names[-1], [f"פסקה ראשונה של מסמך {i}", "המילה חוזרת כאן וגם חוזרת שם", f"סימן{i}"])
            self.scan(maintain=False)                           # כל מסמך – מקטע משלו
        self.assertEqual(self.segments(), 12)
        before = (self.found("חוזרת"), self.found("חוזרת שם", max_gap=0), self.found("סימן7"))
        with mock.patch.object(ix, "MERGE_WINDOW", 3):          # איחוד בצעדים קטנים (כמה עסקאות)
            done = self.db.maintain(max_segments=4)
        self.assertGreater(done["merged"], 1)
        self.assertLessEqual(self.segments(), 4)
        self.assertEqual((self.found("חוזרת"), self.found("חוזרת שם", max_gap=0), self.found("סימן7")), before)
        self.assertEqual(len(before[0]), 24)                    # שני מופעים בכל מסמך
        self.assertEqual(self.rows("segments"), self.segments())

    def test_interrupted_maintenance_is_cleaned_up(self):
        for i in range(6):
            self.write(f"m{i}.docx", [f"מסמך {i} עם המילה קבועה"])
            self.scan(maintain=False)
        calls = []
        self.assertEqual(self.db.maintain(cancelled=lambda: calls.append(1) or len(calls) > 2, max_segments=2)["merged"], 0)
        self.assertEqual(len(self.found("קבועה")), 6)           # ביטול באמצע: החיפוש עדיין נכון
        self.db.maintain(max_segments=2)
        self.assertLessEqual(self.segments(), 2)
        self.assertEqual(len(self.found("קבועה")), 6)
        self.assertEqual(self.rows("segments"), self.segments())

    def test_documents_gone_for_a_month_leave_the_index_and_the_file_shrinks(self):
        big = " ".join(f"מילה{i}" for i in range(3000))
        for i in range(30):
            self.write(f"x{i:02d}.docx", [big + f" סוף{i}"] * 3)
        files = self.scan()
        self.db.mark_seen(files)
        size = self.db.disk_bytes()
        for p in files[:25]:
            os.remove(p)
        now = time.time()
        self.assertEqual(self.db.purge_unseen(now=now + 5 * 86400), 0)          # עוד לא עבר חודש
        self.db.mark_seen(self.files(), now=now + 29 * 86400)                   # מה שעדיין באוסף – נראה שוב
        self.assertEqual(self.db.purge_unseen(now=now + 31 * 86400), 25)
        with mock.patch.object(ix, "RELEASE_MIN_BYTES", 0):     # (בדרך כלל – רק כשהתפנו לפחות 8MB)
            done = self.db.maintain()
        self.assertEqual(done["merged"], 1)
        self.assertEqual(self.rows("files"), 5)
        self.assertEqual(self.rows("texts"), 5)
        self.assertLess(self.db.disk_bytes(), size * 0.6)
        self.assertEqual(self.found("סוף28"), ["x28.docx"] * 3)            # בכל אחת משלוש הפסקאות שלו
        self.assertEqual(self.found("סוף3"), [])

    def test_wal_file_stays_small(self):
        big = " ".join(f"מילה{i}" for i in range(4000))
        for i in range(20):
            self.write(f"w{i:02d}.docx", [big] * 5)
        self.scan()
        wal = self.db_path + "-wal"
        self.assertLess(os.path.getsize(wal) if os.path.exists(wal) else 0, 1024 * 1024)


class AgainstFreshIndexTest(Base):
    def test_after_many_changes_the_index_answers_like_a_new_one(self):
        """עריכות, מחיקות, הוספות ותחזוקה (איחוד מקטעים עם ובלי פסולת) – ובסוף כל סבב החיפוש במפה שמתעדכנת
        נותן בדיוק את מה שנותנת מפה שנבנתה מאפס מאותם קבצים: אותם מסמכים, אותן פסקאות, אותם מקומות."""
        import random
        rnd = random.Random(42)
        words = [f"מילה{i}" for i in range(60)] + ["שלום", "עולם", "תורה", "מצוה", "חכמה"]

        def text():
            return [" ".join(rnd.choice(words) for _ in range(rnd.randint(3, 25))) for _ in range(rnd.randint(1, 6))]

        def hits(db, files, query, **opts):
            res = Searcher(db, 8).search(query, db.file_ids(files), SearchOptions(**opts))
            return sorted((os.path.basename(h.path), h.para_idx, h.span) for h in res.hits)

        names = [f"n{i:02d}.docx" for i in range(30)]
        for name in names:
            self.write(name, text())
        self.scan()
        queries = [("שלום", {}), ("תורה מצוה", dict(max_gap=3, ordered=False)), ("מילה7", {}),
                   ("עולם חכמה", dict(whole_paragraph=True)), ("מילה1*", {})]
        for step in range(12):
            for name in rnd.sample(names, rnd.randint(1, 8)):                 # עריכה
                self.write(name, text())
            if step % 3 == 1:                                                 # מחיקה והוספה
                gone = rnd.choice(names)
                names.remove(gone)
                os.remove(os.path.join(self.dir, gone))
                names.append(f"new{step}.docx")
                self.write(names[-1], text())
            files = self.files()
            self.db.update(self.db.stale_files(files), maintain=False)
            if step % 3 == 1:
                self.db.purge_missing()
            if step % 2:
                with mock.patch.object(ix, "MERGE_WINDOW", 7):
                    self.db.maintain(max_segments=rnd.choice([2, 3, 5]))
            fresh = IndexDB(os.path.join(self.tmp.name, f"fresh{step}.sqlite3"))
            fresh.update(files)
            try:
                for query, opts in queries:
                    self.assertEqual(hits(self.db, files, query, **opts), hits(fresh, files, query, **opts), (step, query))
                self.assertEqual(self.db.postings_size([i for i, _ in self.db.load_vocab()][:5]) >= 0, True)
            finally:
                fresh.close()
        self.assertEqual(self.rows("files"), len(names))


class RobustnessTest(Base):
    def many(self, n=40):
        for i in range(n):
            self.write(f"f{i:02d}.docx", [f"מסמך מספר {i}", f"מילה ייחודית מספר{i}"])
        return self.files()

    def status(self, name):
        return self.db.file_rows([os.path.join(self.dir, name)]).get(os.path.join(self.dir, name))

    def test_many_documents_are_read_in_processes(self):
        files = self.many(70)
        self.assertEqual(self.db.update(self.db.stale_files(files), workers=2), 70)
        self.assertEqual(self.found("ייחודית"), [f"f{i:02d}.docx" for i in range(70)])
        self.assertEqual(self.found("מספר63"), ["f63.docx"])
        self.assertEqual(self.db.stale_files(files), [])

    def test_a_document_that_crashes_the_reader_does_not_stop_the_rest(self):
        files = self.many()
        with mock.patch.dict(os.environ, {"HEBSEARCH_TEST_READER": "crash:f17.docx"}):
            self.assertEqual(self.db.update(self.db.stale_files(files), workers=2), 40)
        row = self.status("f17.docx")
        self.assertEqual(row[3], "error")
        self.assertIn("נכשלה", row[4])
        self.assertEqual(len(self.found("ייחודית")), 39)
        self.assertEqual(self.db.stale_files(files), [])        # לא מנסים שוב עד שהקובץ משתנה

    def test_a_document_that_hangs_is_skipped(self):
        files = self.many(12)
        with mock.patch.dict(os.environ, {"HEBSEARCH_TEST_READER": "hang:f05.docx"}), \
                mock.patch.object(ix, "FILE_TIMEOUT", 2):
            self.assertEqual(self.db.update(self.db.stale_files(files), workers=2), 12)
        self.assertEqual(self.status("f05.docx")[3], "error")
        self.assertEqual(len(self.found("ייחודית")), 11)

    def test_a_document_deleted_during_the_scan(self):
        files = self.many(12)
        stale = self.db.stale_files(files)
        os.remove(files[3])
        os.remove(files[9])
        self.assertEqual(self.db.update(stale, workers=2), 12)
        self.assertEqual(len(self.found("ייחודית")), 10)
        self.assertEqual(self.rows("files"), 10)

    def test_unreadable_document_is_tried_again_next_time(self):
        path = self.write("locked.docx", ["מסמך נעול עם המילה מנעול"])
        with mock.patch.object(ix, "extract_docx", side_effect=PermissionError("locked")):
            self.scan()
        self.assertEqual(self.status("locked.docx")[3], "error")
        self.assertEqual(self.db.stale_files([path]), [path])   # ינסו שוב בסריקה הבאה, גם בלי שהקובץ השתנה
        self.scan()
        self.assertEqual(self.found("מנעול"), ["locked.docx"])
        # קובץ פגום, לעומת זאת, לא נקרא שוב ושוב
        bad = os.path.join(self.dir, "bad.docx")
        with open(bad, "wb") as f:
            f.write(b"not a docx")
        self.scan()
        self.assertEqual(self.status("bad.docx")[3], "error")
        self.assertEqual(self.db.stale_files([bad]), [])


class MigrationTest(unittest.TestCase):
    def test_index_of_the_previous_version_is_rebuilt_and_collections_are_kept(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        path = os.path.join(tmp.name, "old.sqlite3")
        c = sqlite3.connect(path)
        c.executescript("""
            CREATE TABLE meta(key TEXT PRIMARY KEY, value TEXT);
            CREATE TABLE files(id INTEGER PRIMARY KEY, path TEXT UNIQUE NOT NULL, mtime REAL, size INTEGER,
                status TEXT, message TEXT, n_paras INTEGER, word_ids BLOB);
            CREATE TABLE texts(file_id INTEGER PRIMARY KEY, data BLOB);
            CREATE TABLE vocab(id INTEGER PRIMARY KEY, word TEXT UNIQUE NOT NULL);
            CREATE TABLE postings(word_id INTEGER, file_id INTEGER, paras BLOB,
                PRIMARY KEY(word_id, file_id)) WITHOUT ROWID;
            CREATE TABLE baskets(id INTEGER PRIMARY KEY, name TEXT UNIQUE NOT NULL, doc_count INTEGER DEFAULT 0);
            CREATE TABLE basket_items(basket_id INTEGER, path TEXT, kind TEXT, PRIMARY KEY(basket_id, path));
            INSERT INTO meta VALUES('index_version', '4');
            INSERT INTO baskets(id, name) VALUES(1, 'ספרים');
            INSERT INTO basket_items VALUES(1, '/books', 'folder');
            INSERT INTO files(path, mtime, size, status) VALUES('/books/a.docx', 1, 2, 'ok');
        """)
        c.executemany("INSERT INTO postings VALUES(?,?,?)", [(w, 1, os.urandom(400)) for w in range(20000)])
        c.commit()
        c.close()
        old_size = os.path.getsize(path)
        db = IndexDB(path)
        self.addCleanup(db.close)
        self.assertEqual([(b[0], b[1]) for b in db.baskets()], [(1, "ספרים")])
        self.assertEqual(db.basket_items(1), [("/books", "folder")])
        self.assertEqual(db.stats()["files"], 0)
        self.assertEqual(db.stale_files([]), [])
        cols = {r[1] for r in db.conn.execute("PRAGMA table_info(postings)")}
        self.assertEqual(cols, {"seg", "word_id", "n", "data"})
        self.assertLess(db.disk_bytes(), old_size / 10)          # הקובץ התכווץ – לא נשאר בגודל של המפה הישנה
        db.close()
        again = IndexDB(path)                                    # פתיחה נוספת לא מוחקת כלום
        self.assertEqual([(b[0], b[1]) for b in again.baskets()], [(1, "ספרים")])
        again.close()


if __name__ == "__main__":
    unittest.main()
