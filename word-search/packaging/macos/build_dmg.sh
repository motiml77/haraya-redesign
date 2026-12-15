#!/usr/bin/env bash
# יוצר קובץ dmg עם התוכנה וקיצור לתיקיית Applications (גרירה להתקנה).
# שימוש: build_dmg.sh <path/HebDocSearch.app> <out.dmg>
set -euo pipefail
APP="$1"; OUT="$2"
STAGE="$(mktemp -d)"
cp -R "$APP" "$STAGE/"
ln -s /Applications "$STAGE/Applications"
rm -f "$OUT"
# hdiutil נכשל לפעמים ב-"Resource busy" (בעיקר במכונות הבנייה של GitHub) – מנסים שוב אחרי המתנה קצרה
for attempt in 1 2 3 4 5; do
  if hdiutil create -volname "חיפוש במסמכים" -srcfolder "$STAGE" -ov -format UDZO "$OUT"; then
    break
  fi
  if [ "$attempt" = 5 ]; then
    echo "hdiutil create failed $attempt times" >&2
    exit 1
  fi
  rm -f "$OUT"
  sleep $((attempt * 5))
done
rm -rf "$STAGE"
