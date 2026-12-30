#!/bin/sh
# Writes SHA256SUMS.txt next to TrackVice.msi and TrackVice.exe, as sha256sum writes it: "<hash>  <file>" lines.
# It lists the files of a release: the MSI, the exe and the scripts in agent/. TrackVice checks an update against it.
# The last line names the version, "# TrackVice <version>", as release.ps1 writes it: a TrackVice with the release key
# installs only from a list that names the version it installs. sha256sum -c skips that line with a warning.
set -e
cd "$(dirname "$0")"
for f in TrackVice.msi TrackVice.exe agent/Install-TrackViceAgent.ps1 agent/Install-TrackViceAgent-Links.ps1 agent/Install-TrackViceAgent-Share.ps1 agent/New-TrackViceCustomer.ps1; do
  [ -f "$f" ] || { echo "$f was not found." >&2; exit 1; }
done
version=$(sed -n 's/.*AssemblyInformationalVersion("\([^"]*\)").*/\1/p' src/AssemblyInfo.cs | head -n 1)
[ -n "$version" ] || { echo "No version was found in src/AssemblyInfo.cs." >&2; exit 1; }
{
  sha256sum TrackVice.msi TrackVice.exe
  (cd agent && sha256sum Install-TrackViceAgent.ps1 Install-TrackViceAgent-Links.ps1 Install-TrackViceAgent-Share.ps1 New-TrackViceCustomer.ps1)
  printf '# TrackVice %s\n' "$version"
} > SHA256SUMS.txt.tmp
mv SHA256SUMS.txt.tmp SHA256SUMS.txt
cat SHA256SUMS.txt
