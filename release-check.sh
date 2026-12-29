#!/bin/sh
# Checks a release before it is built, signed or published, and stops at the first problem:
#   1. one version in src/AssemblyInfo.cs, TrackVice.wxs, live/contract/contract.json (pageVersion), src/LiveViewContract.cs
#      (PageVersion, taken from the assembly) and the built live page;
#   2. a top section in CHANGELOG.md for that version, with its date and at least one item;
#   3. no Linux paths (/tmp/, /root/, /home/) in docs/images: in the PNG bytes always, and in the pictures' text when
#      tesseract is installed (TV_NO_OCR=1 skips it);
#   4. no tracked file with a word from the list of words that must not be in the repository (see below).
#   5. the version in the README badge, What's new in README.md, ROADMAP.md and the bug form;
#   6. the live page of the release before this one is in Released in src/LiveViewPage.cs, when its tag is here;
#   7. the release key: with a key in src/ReleaseSignature.cs, SECURITY.md has its fingerprint and the public key, and no
#      RELEASE-KEY-FINGERPRINT;
#   8. the built files, when SHA256SUMS.txt is of this version: each has the hash in the list, TrackVice.exe is newer
#      than what it is built from, and the exe inside the MSI is the same file.
# Then it builds and runs the tests, unless --no-tests is given. When the files of this version are built already and
# pass 8, they are not built again: the files that are tested are the files that are published.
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

# 5. The version where people read it.
grep -q "badge/version-$asm-" README.md && grep -q "alt=\"Version $asm\"" README.md || fail "the version badge in README.md is not $asm. Run ./bump.sh."
grep -q "^## What's new in $asm\$" README.md || fail "README.md has no heading \"What's new in $asm\". Write its What's new, and move the one before to docs/HISTORY.md."
grep -q "(latest: TrackVice $asm)" ROADMAP.md || fail "ROADMAP.md does not say \"(latest: TrackVice $asm)\". Run ./bump.sh."
grep -q "placeholder: \"$asm\"" .github/ISSUE_TEMPLATE/bug_report.yml || fail "the example version in .github/ISSUE_TEMPLATE/bug_report.yml is not $asm. Run ./bump.sh."
echo "README.md, ROADMAP.md and the bug form say $asm."

# 6. The live page of the release before this one, so Check my setup knows the page that customers have now.
before=$(sed -n 's/^## TrackVice \([0-9.]*\)$/\1/p' CHANGELOG.md | sed -n 2p)
if [ -n "$before" ] && git cat-file -e "v$before:live/TrackVice.live.html" 2>/dev/null; then
  old=$(git show "v$before:live/TrackVice.live.html" | sha256sum | cut -d ' ' -f 1)
  grep -q "\"$before\", \"$old\"" src/LiveViewPage.cs || fail "Released in src/LiveViewPage.cs does not have the live page of $before. Add: \"$before\", \"$old\""
  echo "Released in src/LiveViewPage.cs has the live page of $before."
else
  echo "The live page of ${before:-the release before} was not checked: its tag is not here (git fetch --tags)."
fi

# 7. The release key. The fingerprint is the SHA-256 of the public key in DER form, as docs/RELEASE.md makes it.
key=$(sed -n 's/.*public const string PublicKeyHex = "\(Modulus=\)\{0,1\}\([0-9A-Fa-f]*\)";.*/\2/p' src/ReleaseSignature.cs | head -n 1)
if [ -n "$key" ]; then
  want=""
  pem=""
  if command -v python3 >/dev/null 2>&1; then
    want=$(python3 - "$key" <<'PY'
import hashlib, sys
def tlv(tag, body):
    n = len(body)
    size = bytes([n]) if n < 128 else (lambda b: bytes([128 + len(b)]) + b)(n.to_bytes((n.bit_length() + 7) // 8, 'big'))
    return bytes([tag]) + size + body
def number(v):
    return tlv(2, v.to_bytes(v.bit_length() // 8 + 1, 'big'))
rsa = tlv(0x30, number(int(sys.argv[1], 16)) + number(65537))
der = tlv(0x30, bytes.fromhex('300d06092a864886f70d0101010500') + tlv(3, b'\0' + rsa))
import base64
print(hashlib.sha256(der).hexdigest())
print(base64.b64encode(der).decode())
PY
)
    pem=$(printf '%s\n' "$want" | sed -n 2p)
    want=$(printf '%s\n' "$want" | sed -n 1p)
  fi
  if grep -q 'RELEASE-KEY-FINGERPRINT' SECURITY.md; then
    fail "src/ReleaseSignature.cs has a release key, but SECURITY.md still has the placeholder RELEASE-KEY-FINGERPRINT. Put the fingerprint there${want:+: $want}, and the public key under it (docs/RELEASE.md, The release key).${pem:+
The public key:
-----BEGIN PUBLIC KEY-----
$(printf '%s' "$pem" | fold -w 64)
-----END PUBLIC KEY-----}"
  fi
  if [ -n "$want" ]; then
    grep -q "$want" SECURITY.md || fail "SECURITY.md does not have the fingerprint of the release key in src/ReleaseSignature.cs: $want"
    tr -d '\r\n ' < SECURITY.md | grep -qF "BEGINPUBLICKEY-----$pem" || fail "SECURITY.md does not have the public release key itself under its fingerprint (docs/RELEASE.md, The release key)."
    echo "SECURITY.md has the fingerprint and the public key of the release key."
  else
    echo "SECURITY.md has no placeholder. Its fingerprint was not compared (no python3)."
  fi
else
  grep -q 'PublicKeyHex = Placeholder;' src/ReleaseSignature.cs || fail "PublicKeyHex in src/ReleaseSignature.cs is not the placeholder and not a key in hexadecimal."
  echo "No release key in src/ReleaseSignature.cs yet: updates are checked against SHA256SUMS.txt alone."
fi

# 8. The built files. A list of another version is left over from an earlier build, and is not looked at.
packaged=0
if [ -f SHA256SUMS.txt ] && grep -qx "# TrackVice $asm" SHA256SUMS.txt; then
  for f in TrackVice.msi TrackVice.exe Install-TrackViceAgent.ps1 Install-TrackViceAgent-Links.ps1 Install-TrackViceAgent-Share.ps1 New-TrackViceCustomer.ps1; do
    at="$f"
    [ -f "$at" ] || at="agent/$f"
    [ -f "$at" ] || fail "$f was not found, but SHA256SUMS.txt is of $asm. Run ./package.sh again."
    listed=$(awk -v f="$f" '$2 == f { print $1 }' SHA256SUMS.txt)
    have=$(sha256sum "$at" | cut -d ' ' -f 1)
    [ "$listed" = "$have" ] || fail "$f is not the file in SHA256SUMS.txt (listed ${listed:-nothing}, found $have). It was built or changed after ./package.sh. Run ./package.sh and test again."
  done
  newer=$(find src live/TrackVice.live.html CHANGELOG.md TrackVice.ico TrackVice.wxs -type f -newer TrackVice.exe | head -n 5)
  [ -z "$newer" ] || fail "TrackVice.exe is older than what it is built from. Run ./package.sh and test again. Newer:
$newer"
  if command -v msiextract >/dev/null 2>&1; then
    out=$(mktemp -d)
    msi="$PWD/TrackVice.msi"
    (cd "$out" && msiextract "$msi" >/dev/null 2>&1) || true
    inside=$(find "$out" -type f -name 'TrackVice.exe' | head -n 1)
    if [ -n "$inside" ] && cmp -s "$inside" TrackVice.exe; then same=1; else same=0; fi
    rm -rf "$out"
    [ "$same" = 1 ] || fail "the TrackVice.exe inside TrackVice.msi is not TrackVice.exe. Run ./package.sh and test again."
    echo "The files in SHA256SUMS.txt are the built files, and the MSI holds the same TrackVice.exe."
  else
    echo "The files in SHA256SUMS.txt are the built files. The exe inside the MSI was not compared (no msiextract)."
  fi
  packaged=1
else
  echo "No files of $asm from ./package.sh here, so no built file was checked."
fi

if [ "$1" != "--no-tests" ]; then
  if [ "$packaged" = 1 ]; then echo "The built files are kept as they are."; else ./build.sh; fi
  ./tests/run.sh
fi
echo "release-check: all checks passed for TrackVice $asm."
