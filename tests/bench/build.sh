#!/bin/sh
# Builds tests/bench/UiBench.exe: all of TrackVice with the speed benches. Not part of the test run.
set -e
cd "$(dirname "$0")/../.."
API=/usr/lib/mono/4.5-api
SRC=$(ls src/*.cs | sort)
mcs -langversion:5 -target:exe -platform:anycpu -optimize+ -warn:4 -noconfig -nostdlib -main:TrackVice.Bench.BenchMain \
  -r:$API/mscorlib.dll -r:$API/System.dll -r:$API/System.Core.dll -r:$API/System.Xml.dll -r:$API/System.Runtime.Serialization.dll \
  -r:$API/System.Management.dll -r:$API/System.Drawing.dll -r:$API/System.Windows.Forms.dll -r:$API/System.IO.Compression.dll -r:$API/System.Security.dll \
  -resource:TrackVice.ico,TrackVice.ico -resource:CHANGELOG.md,TrackVice.CHANGELOG.md -out:tests/bench/UiBench.exe $SRC tests/bench/*.cs
echo BENCH_OK
