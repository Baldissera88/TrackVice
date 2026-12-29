#!/bin/sh
# Sets a new TrackVice version: TrackVice.wxs (with a new product code), src/AssemblyInfo.cs, tests/Stubs.cs, the README badge, the latest version in ROADMAP.md,
# the example version in .github/ISSUE_TEMPLATE/bug_report.yml
# and the live page version (live/contract/contract.json, and live/TrackVice.live.html rebuilt when Node is installed),
# and adds an empty dated section for it at the top of CHANGELOG.md, or dates the section that is there with "Not released yet.".
# Usage: ./bump.sh <major.minor.patch>
set -e
cd "$(dirname "$0")"

new="$1"
if ! printf '%s\n' "$new" | grep -Eq '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$'; then
  echo "Usage: $0 <major.minor.patch>, for example $0 1.2.0" >&2
  exit 2
fi

current=$(sed -n 's/^ *Version="\([^"]*\)".*/\1/p' TrackVice.wxs | head -n 1)
if [ -z "$current" ]; then
  echo "No Version was found in TrackVice.wxs." >&2
  exit 1
fi

# The highest of the two versions comes last when sorted by number, part by part.
highest=$(printf '%s\n%s\n' "$current" "$new" | sort -t. -k1,1n -k2,2n -k3,3n | tail -n 1)
if [ "$new" = "$current" ] || [ "$highest" != "$new" ]; then
  echo "$new is not higher than the current version $current." >&2
  exit 1
fi
# A section written before the version is set has "Not released yet." as its date line: it gets the date instead of a
# new section. Any other section for the version is refused.
premade=0
if grep -q "^## TrackVice $new\$" CHANGELOG.md; then
  if awk -v v="## TrackVice $new" '$0 == v { getline; getline; found = ($0 == "Not released yet.") ; exit } END { exit found ? 0 : 1 }' CHANGELOG.md; then
    premade=1
  else
    echo "CHANGELOG.md already has a section for $new." >&2
    exit 1
  fi
fi

if [ -r /proc/sys/kernel/random/uuid ]; then
  guid=$(cat /proc/sys/kernel/random/uuid)
else
  guid=$(uuidgen)
fi
guid=$(printf '%s' "$guid" | tr 'a-f' 'A-F')

sed -i \
  -e "s/<Product Id=\"[^\"]*\"/<Product Id=\"$guid\"/" \
  -e "s/^\( *\)Version=\"[^\"]*\"/\1Version=\"$new\"/" \
  -e "s/DefaultVersion=\"[^\"]*\"/DefaultVersion=\"$new.0\"/" \
  TrackVice.wxs
sed -i \
  -e "s/AssemblyVersion(\"[^\"]*\")/AssemblyVersion(\"$new.0\")/" \
  -e "s/AssemblyFileVersion(\"[^\"]*\")/AssemblyFileVersion(\"$new.0\")/" \
  -e "s/AssemblyInformationalVersion(\"[^\"]*\")/AssemblyInformationalVersion(\"$new\")/" \
  src/AssemblyInfo.cs
sed -i -e "s/\(string Version { get { return \"\)[^\"]*\"/\1$new\"/" tests/Stubs.cs
# The version badge at the top of README.md.
sed -i \
  -e "s/alt=\"Version [0-9.]*\"/alt=\"Version $new\"/" \
  -e "s#badge/version-[0-9.]*-#badge/version-$new-#" \
  README.md
sed -i -e "s/(latest: TrackVice [0-9.]*)/(latest: TrackVice $new)/" ROADMAP.md
# The example version in the bug form.
sed -i -e "s/^\( *placeholder: \)\"[0-9][0-9.]*\"/\1\"$new\"/" .github/ISSUE_TEMPLATE/bug_report.yml
sed -i -e "s/\"pageVersion\": \"[0-9.]*\"/\"pageVersion\": \"$new\"/" live/contract/contract.json
# The built live page holds the page version too. Without Node it is left as it was, and release-check.sh says so.
pagebuilt=0
if command -v node >/dev/null 2>&1 && node live/build.mjs >/dev/null; then pagebuilt=1; fi

date=$(LC_ALL=C date +'%-d %B %Y')
if [ "$premade" = 1 ]; then
  awk -v v="## TrackVice $new" -v d="$date" '
    state == 1 && $0 == "Not released yet." { print d "."; state = 2; next }
    state == 0 && $0 == v { state = 1 }
    { print }
  ' CHANGELOG.md > CHANGELOG.md.new
else
  awk -v v="$new" -v d="$date" '
    !done && /^## / { print "## TrackVice " v; print ""; print d "."; print ""; done = 1 }
    { print }
  ' CHANGELOG.md > CHANGELOG.md.new
fi
mv CHANGELOG.md.new CHANGELOG.md

for f in TrackVice.wxs src/AssemblyInfo.cs tests/Stubs.cs README.md ROADMAP.md .github/ISSUE_TEMPLATE/bug_report.yml live/contract/contract.json; do
  if ! grep -q "$new" "$f"; then
    echo "$f was not changed. Check it by hand." >&2
    exit 1
  fi
done

echo "TrackVice $current -> $new, product code {$guid}"
echo "Changed TrackVice.wxs, src/AssemblyInfo.cs, tests/Stubs.cs, the README badge, ROADMAP.md, the bug form, live/contract/contract.json and CHANGELOG.md."
if [ "$pagebuilt" = 1 ]; then echo "Built live/TrackVice.live.html with page version $new."; else echo "Run node live/build.mjs to build live/TrackVice.live.html with page version $new." >&2; fi
echo "Before the release, by hand: What's new in README.md, docs/HISTORY.md, and the SHA-256 of the live page of $current in Released (src/LiveViewPage.cs). ./release-check.sh says what is missing."
echo "Write the changes in CHANGELOG.md, then build, test and commit."
