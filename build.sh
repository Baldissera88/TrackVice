#!/bin/sh
# Builds TrackVice.exe with Mono. Every src/*.cs file is compiled.
set -e
cd "$(dirname "$0")"
API=/usr/lib/mono/4.5-api
# The same order everywhere, whatever the language of the PC: the same commit and the same Mono then give the same exe.
SRC=$(ls src/*.cs | LC_ALL=C sort)
# The live view page: the built live/TrackVice.live.html (or live/index.html) when it is there, else a placeholder page that says so.
LIVE=live/TrackVice.live.html
[ -f "$LIVE" ] || LIVE=live/index.html
[ -f "$LIVE" ] || LIVE=src/LiveViewPlaceholder.html
# The day of the build goes into the exe (src/BuildInfo.cs reads it), in UTC and in English. SOURCE_DATE_EPOCH, when
# set, gives the day instead, so a build can be repeated.
mkdir -p out
if [ -n "$SOURCE_DATE_EPOCH" ]; then BUILD_DATE=$(LC_ALL=C date -u -d "@$SOURCE_DATE_EPOCH" '+%-d %B %Y'); else BUILD_DATE=$(LC_ALL=C date -u '+%-d %B %Y'); fi
printf '[assembly: System.Reflection.AssemblyMetadata("BuildDate", "%s")]\n' "$BUILD_DATE" > out/BuildDate.cs
SRC="$SRC out/BuildDate.cs"
mcs -langversion:5 -target:winexe -platform:anycpu -optimize+ -warn:4 -warnaserror+ -noconfig -nostdlib \
  -r:$API/mscorlib.dll -r:$API/System.dll -r:$API/System.Core.dll -r:$API/System.Xml.dll -r:$API/System.Runtime.Serialization.dll \
  -r:$API/System.Management.dll -r:$API/System.Drawing.dll -r:$API/System.Windows.Forms.dll -r:$API/Accessibility.dll -r:$API/System.IO.Compression.dll -r:$API/System.Security.dll \
  -win32icon:TrackVice.ico -resource:TrackVice.ico,TrackVice.ico -resource:CHANGELOG.md,TrackVice.CHANGELOG.md -resource:$LIVE,TrackVice.live.html -out:TrackVice.exe $SRC
echo EXE_OK
