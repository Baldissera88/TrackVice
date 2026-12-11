#!/bin/sh
# Checks a release before it is built, signed or published, and stops at the first problem:
#   1. one version in src/AssemblyInfo.cs, TrackVice.wxs, live/contract/contract.json (pageVersion), src/LiveViewContract.cs
#      (PageVersion, taken from the assembly) and the built live page;
#   2. a top section in CHANGELOG.md for that version, with its date and at least one item;
#   3. no Linux paths (/tmp/, /root/, /home/) in docs/images: in the PNG bytes always, and in the pictures' text when
#      tesseract is installed (TV_NO_OCR=1 skips it);
#   4. no tracked file with a word from the list of words that must not be in the repository (see below).
# Then it builds and runs the tests, unless --no-tests is given.
# Usage: ./release-check.sh [--no-tests]
set -e
cd "$(dirname "$0")"

fail() {
  echo "release-check: $*" >&2
  exit 1
}

# 1. Versions.
asm=$(sed -n 's/.*AssemblyInformationalVersion("\([^"]*\)").*/\1/p' src/AssemblyInfo.cs | head -n 1)
[ -n "$asm" ] || fail "no AssemblyInformationalVersion in src/AssemblyInfo.cs."
wxs=$(sed -n 's/^ *Version="\([^"]*\)".*/\1/p' TrackVice.wxs | head -n 1)
[ "$wxs" = "$asm" ] || fail "TrackVice.wxs has $wxs, src/AssemblyInfo.cs has $asm. Run ./bump.sh."
page=$(sed -n 's/.*"pageVersion": *"\([^"]*\)".*/\1/p' live/contract/contract.json | head -n 1)
[ "$page" = "$asm" ] || fail "live/contract/contract.json has pageVersion $page, src/AssemblyInfo.cs has $asm. Run ./bump.sh, or set it and run node live/build.mjs."
grep -q 'PageVersion = AppVersion()' src/LiveViewContract.cs || fail "src/LiveViewContract.cs must take PageVersion from the assembly version (AppVersion()), not a fixed text."
if [ -f live/TrackVice.live.html ]; then
  built=$(grep -o '"pageVersion":"[^"]*"' live/TrackVice.live.html | head -n 1 | sed 's/.*:"\([^"]*\)"/\1/')
  [ "$built" = "$asm" ] || fail "live/TrackVice.live.html was built with pageVersion $built, not $asm. Run node live/build.mjs."
  if command -v node >/dev/null 2>&1; then
    node live/build.mjs --check >/dev/null || fail "live/TrackVice.live.html is not what live/build.mjs writes. Run node live/build.mjs."
  fi
fi
echo "Version $asm in AssemblyInfo, TrackVice.wxs, contract.json, LiveViewContract.cs and the live page."

# 2. The changelog.
top=$(sed -n 's/^## TrackVice \(.*\)$/\1/p' CHANGELOG.md | head -n 1)
[ -n "$top" ] || fail "CHANGELOG.md has no '## TrackVice <version>' section."
[ "$top" = "$asm" ] || fail "the top section of CHANGELOG.md is $top, the version is $asm."
awk '
  /^## / { n++; if (n == 2) exit; next }
  n == 1 && /^[0-9]+ [A-Z][a-z]+ [0-9]{4}\.$/ { dated = 1 }
  n == 1 && /^- / { items++ }
  END { exit (dated && items > 0) ? 0 : 1 }
' CHANGELOG.md || fail "the section TrackVice $top in CHANGELOG.md has no date line or no items. Write it first."
echo "CHANGELOG.md starts with TrackVice $top, dated, with items."

# 3. Linux paths in the pictures.
bad=""
for f in docs/images/*.png; do
  if grep -a -q -e '/tmp/' -e '/root/' -e '/home/' "$f"; then bad="$bad $f"; fi
done
[ -z "$bad" ] || fail "Linux paths in the bytes of:$bad"
if [ "${TV_NO_OCR:-0}" != 1 ] && command -v tesseract >/dev/null 2>&1 && command -v convert >/dev/null 2>&1; then
  work=$(mktemp -d)
  trap 'rm -rf "$work"' EXIT
  # Small text reads well only enlarged; one picture per process, four at a time.
  # A picture that convert or tesseract cannot read says so, instead of ending the check without a word.
  ls docs/images/*.png | xargs -P 4 -I {} sh -c 'b=$(basename "{}" .png)
    convert "{}" -resize 300% -colorspace Gray "$1/$b.png" 2>"$1/$b.err" || { echo "release-check: convert could not read {}: $(head -c 400 "$1/$b.err")" >&2; exit 1; }
    tesseract "$1/$b.png" "$1/$b" >/dev/null 2>"$1/$b.err" || { echo "release-check: tesseract could not read {}: $(head -c 400 "$1/$b.err")" >&2; exit 1; }' _ "$work" \
    || fail "the pictures in docs/images could not all be read (see above). Fix them, or set TV_NO_OCR=1 to skip reading their text."
  hits=$(grep -l -e '/tmp/' -e '/root/' -e '/home/' "$work"/*.txt 2>/dev/null | sed 's#.*/##; s#\.txt$#.png#' | tr '\n' ' ')
  [ -z "$hits" ] || fail "the text of these pictures in docs/images shows a Linux path: $hits Retake them, see Screenshots in docs/RELEASE.md."
  echo "No Linux paths in docs/images (read with tesseract)."
else
  echo "No Linux paths in the bytes of docs/images. Their text was not read (TV_NO_OCR=1, or no tesseract)."
fi

# 4. Words that must not be in any tracked file. The list is kept encoded, so this file does not hold them either:
# names of writing tools and their makers, matched in any case, and one short upper-case word as a whole word.
# A third-party notice file may name the one web address that such a notice can need.
words=$(printf '%s' 'Y2xhdWRlfGFudGhyb3BpYw==' | base64 -d)
short=$(printf '%s' 'QUk=' | base64 -d)
allow=$(printf '%s' 'Y2xhdWRlXC5haQ==' | base64 -d)
found=$( (git grep -n -I -i -E "$words" -- . ':!release-check.sh' || true; git grep -n -I -w -e "$short" -- . ':!release-check.sh' || true) \
  | grep -v -i -E "^[^:]*(NOTICE|THIRD)[^:]*:[0-9]+:.*$allow" || true)
[ -z "$found" ] || fail "tracked files have words that must not be in the repository:
$found"
echo "No tracked file has a word from the list."

if [ "$1" != "--no-tests" ]; then
  ./build.sh
  ./tests/run.sh
fi
echo "release-check: all checks passed for TrackVice $asm."
