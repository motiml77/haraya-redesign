"""בניית תבנית התאמה למילת חיפוש.

התבנית לא רצה על הטקסט עצמו אלא על אוצר המילים (רשימת המילים הייחודיות
שבאינדקס), ולכן גם תבנית "רחבה" עם הטיות היא זולה: עשרות אלפי מילים
במקום מיליוני מופעים.

כל המילים כאן כבר מנורמלות (בלי ניקוד, בלי אותיות סופיות).

מבנה התבנית:
    [אותיות שימוש] [תחילית בניין/זמן] גזע [סיומת]

 * אותיות שימוש: ו, ש/כש/מש/לכש, ב/כ/ל/מ, ה   – לפי סדר הופעתן בעברית.
 * הטיות: הסרת סיומת מהשאילתה (הליכה → הליכ), הסרת אמות קריאה פנימיות
   (הליכ → הלכ), ובחיפוש מתירים ו/י בין אותיות הגזע (הלכ → הליכה, הולך)
   וסיומות ותחיליות של נטיית פעלים ושמות.
 * שורשים שאות ראשונה שלהם (י/נ/ה) נשמטת בנטייה: הלך → ילך, וילך, ללכת;
   ירד → תרד, לרדת.
 זהו קירוב היוריסטי ולא מנתח מורפולוגי מלא.
 * כתיב מלא וחסר / אהו"י: העיצורים קבועים, ובכל מקום ביניהם אותיות הכתיב יכולות להיות שונות באות אחת
   ממה שהוקלד (עוד אות, פחות אות; ב"כל אהו״י" גם אות מוחלפת).
"""

import re
from dataclasses import dataclass

from .normalize import normalize_word, strip_finals

PROCLITICS = "ו?(?:ש|כש|מש|לכש)?[בכלמ]?ה?"
VERB_PREFIXES = "(?:הת|נת|מת|ית|את|תת|[איתנמה])?"
# פעלים שאות השורש הראשונה נשמטת: עתיד (ילך, וכשתלך) ושם פועל (ללכת, בלכתו)
WEAK_FIRST = "יהנ"
FUTURE_PROCLITICS = "ו?(?:ש|כש)?ל?[איתנ]"
INFINITIVE_PROCLITICS = "ו?[בכל]?"

_SUFFIXES_RAW = [
    "ה", "ת", "ית", "ות", "ים", "ין", "י", "ו", "הו", "נו", "ני", "ך", "כה",
    "כם", "כן", "הם", "הן", "ם", "ן", "תי", "תה", "תם", "תן", "יה", "יו",
    "יהם", "יהן", "יך", "יכם", "יכן", "ינו", "ותי", "ותיו", "ותיה", "ותינו",
    "ותיכם", "ותיכן", "ותיהם", "ותיהן", "ותיך", "תו", "תך", "תנו", "תיו",
    "יות", "יים", "ייה", "יית", "נה", "ונה", "יא",
]
SUFFIXES = sorted({strip_finals(s) for s in _SUFFIXES_RAW}, key=len, reverse=True)
SUFFIX_RE = "(?:" + "|".join(SUFFIXES) + ")?"

AHEVI_SETS = {"none": "", "vy": "וי", "all": "אהוי"}
MATRES = "וי"
WILDCARDS = "*?"


@dataclass(frozen=True)
class MatchOptions:
    prefixes: bool = True        # לאפשר אותיות שימוש בתחילת המילה
    inflections: bool = False    # הטיות (סיומות, תחיליות פעליות, ו/י בגזע)
    ahevi: str = "none"          # "none" | "vy" | "all"


def normalize_query_word(word: str) -> str:
    """נרמול מילת שאילתה תוך שמירה על תווי כוכבית/סימן שאלה."""
    parts = re.split(r"([*?])", word)
    return "".join(p if p in WILDCARDS else normalize_word(p) for p in parts)


def _stems(core: str, inner: bool = True):
    """גזעים אפשריים למילת השאילתה (כולל המילה עצמה). inner=False – בלי הגרסאות שבהן הושמטו ו/י מאמצע
    הגזע (ב"כתיב מלא וחסר" זה נעשה ממילא, אות אחת בכל מקום – ושני הדברים יחד מרחיבים יותר מדי)."""
    stems = {core}
    if any(c in WILDCARDS for c in core):
        return stems
    cands = {core}
    for suf in SUFFIXES:
        if core.endswith(suf) and len(core) - len(suf) >= 3:
            cands.add(core[: -len(suf)])
    for c in list(cands):
        stems.add(c)
        bare = c[0] + "".join(ch for ch in c[1:-1] if ch not in MATRES) + c[-1] if len(c) > 2 else c
        if inner and len(bare) >= 3:
            stems.add(bare)
    for c in list(stems):
        # גזרת ל"ה: בנה → בנ (בנית, בונים, בניה)
        if len(c) == 3 and c.endswith("ה"):
            stems.add(c[:-1])
    return {s for s in stems if len(s) >= 2 or s == core}


def _letters_pattern(word: str, gap: str, edges: bool) -> str:
    out = []
    for ch in word:
        if ch == "*":
            out.append("[^\\n]*")
        elif ch == "?":
            out.append("[^\\n]")
        else:
            out.append(re.escape(ch))
    body = gap.join(out) if gap else "".join(out)
    if edges and gap:
        body = gap + body + gap
    return body


FINAL_MATRES = "אה"      # אם קריאה בסוף מילה (מילתא ↔ מילתה, שמרה ↔ שמר); ו/י בסוף מילה הן סיומת, לא כתיב


def _gap_pattern(gap: str, letters: str, substitute: bool, leading: bool = False, trailing: bool = False) -> str:
    """מה שמותר במקום רצף של אותיות כתיב (ו/י, או אהו״י) בין שני עיצורים של מילת החיפוש: הרצף כפי שהוקלד,
    בלי אות אחת ממנו, או עם אות אחת נוספת (וב"כל אהו״י" – גם אות אחת מוחלפת: מילתא ↔ מילתה).

    בקצוות המילה זה כתיב רק בפנים: האות הראשונה של המילה לא משתנה ולא נוספת אות לפניה (סמן ≠ יסמן – זו
    תחילית), ובסוף המילה רק א/ה יכולות להתווסף, להישמט או להתחלף (סמן ≠ סמני, שלו ≠ של – אלה סיומות)."""
    n = len(gap)
    finals = "".join(c for c in FINAL_MATRES if c in letters)
    variants = {gap}
    for i in range(n):
        if leading and i == 0:
            continue                                       # האות הראשונה של המילה
        last = trailing and i == n - 1
        if last and gap[i] not in finals:
            continue                                       # ו/י בסוף המילה
        variants.add(gap[:i] + gap[i + 1:])
        if substitute:
            for c in (finals if last else letters):
                variants.add(gap[:i] + c + gap[i + 1:])
    for i in range(n + 1):
        if leading and i == 0:
            continue                                       # לפני תחילת המילה
        for c in (finals if trailing and i == n else letters):
            variants.add(gap[:i] + c + gap[i:])
    optional = "" in variants
    variants.discard("")
    if not variants:
        return ""
    singles = sorted(v for v in variants if len(v) == 1)
    parts = sorted((v for v in variants if len(v) > 1), key=lambda v: (-len(v), v))
    if singles:
        parts.append("[" + "".join(singles) + "]")
    return "(?:" + "|".join(parts) + ")" + ("?" if optional else "")


def _spelling_pattern(word: str, letters: str, substitute: bool) -> str:
    """כתיב מלא וחסר: העיצורים של המילה קבועים, ובכל מקום ביניהם אותיות הכתיב יכולות להיות שונות באות אחת
    ממה שהוקלד. כך 'מילויי' מוצא את עצמו ואת 'מילוי' / 'מלויי', אבל לא את 'מול'; 'שמרה' מוצא 'שמירה'
    ו'שומרה'."""
    tokens, gaps = [], [""]
    for ch in word:
        if ch in letters:
            gaps[-1] += ch
        else:
            tokens.append(ch)
            gaps.append("")
    out = []
    for i, gap in enumerate(gaps):
        out.append(_gap_pattern(gap, letters, substitute, leading=i == 0, trailing=i == len(gaps) - 1))
        if i < len(tokens):
            ch = tokens[i]
            out.append("[^\\n]*" if ch == "*" else "[^\\n]" if ch == "?" else re.escape(ch))
    return "".join(out)


def word_pattern(word: str, opts: MatchOptions) -> str:
    """מחזיר regex (ללא עוגנים) שמתאר את כל הצורות המותרות של המילה.

    אפשרות רחבה יותר תמיד מוצאת גם את כל מה שהצרה ממנה מוצאת: "מלא וחסר" כולל את "כפי שהוקלד", ו"כל
    אהו״י" כולל את "מלא וחסר" – ולכן התבנית היא איחוד של הרמות עד הרמה שנבחרה."""
    core = normalize_query_word(word)
    if not core:
        return ""
    levels = {"none": [""], "vy": ["", "vy"], "all": ["", "vy", "all"]}.get(opts.ahevi, [""])
    patterns = []
    for level in levels:
        p = _level_pattern(core, opts, AHEVI_SETS.get(level, ""))
        if p and p not in patterns:
            patterns.append(p)
    if len(patterns) == 1:
        return patterns[0]
    return "|".join(f"(?:{p})" for p in patterns)


def _level_pattern(core: str, opts: MatchOptions, ahevi: str) -> str:
    """התבנית של רמת כתיב אחת: "" – כפי שהוקלד, "וי" – מלא וחסר, "אהוי" – כל אהו״י."""
    if ahevi:
        def consonants(letters):
            return "".join(c for c in core if c not in letters and c not in WILDCARDS)
        if len(consonants(ahevi)) < 2 and ahevi != AHEVI_SETS["vy"]:
            # בלי אותיות אהו״י נשארות פחות משתי אותיות (אהבה ← ב): התבנית רחבה מדי – מגבילים ל-ו/י
            ahevi = AHEVI_SETS["vy"]
        if not consonants(ahevi):
            ahevi = ""                       # מילה שכולה אותיות כתיב (הוא, היא) – כפי שהוקלדה
    substitute = ahevi == AHEVI_SETS["all"]

    def form(text, gap):
        if ahevi:
            return _spelling_pattern(text, ahevi, substitute)
        return _letters_pattern(text, gap, edges=False)

    if opts.inflections:
        stems = _stems(core, inner=not ahevi)
        gap = "[וי]?"
        alts = sorted({form(s, gap) for s in stems}, key=len, reverse=True)
        stem_re = "(?:" + "|".join(alts) + ")"
        pre = f"{PROCLITICS}{VERB_PREFIXES}" if opts.prefixes else VERB_PREFIXES
        pattern = f"{pre}{stem_re}{SUFFIX_RE}"
        weak = {s[1:] for s in stems if len(s) == 3 and s[0] in WEAK_FIRST}
        if weak:
            rest = "(?:" + "|".join(form(w, gap) for w in sorted(weak)) + ")"
            fut = FUTURE_PROCLITICS if opts.prefixes else "[איתנ]"
            inf = INFINITIVE_PROCLITICS if opts.prefixes else ""
            pattern += f"|{fut}{rest}{SUFFIX_RE}|{inf}{rest}ת{SUFFIX_RE}"
        return pattern

    stem_re = form(core, "")
    if opts.prefixes:
        return f"{PROCLITICS}(?:{stem_re})"
    return stem_re


def term_regex(alternatives, opts: MatchOptions):
    """regex מקומפל לחיפוש שורה-שורה באוצר המילים (מחרוזת מופרדת ב-\\n)."""
    pats = [p for p in (word_pattern(a, opts) for a in alternatives) if p]
    if not pats:
        return None
    return re.compile("^(?:" + "|".join(f"(?:{p})" for p in pats) + ")$", re.M)
