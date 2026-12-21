#!/usr/bin/env bash
# Builds Gebeta Scan, the program for PCs with a scanner (docs/scanner.md), into artifacts/scanner/:
# a zip for Windows and a tar.gz for Linux. .NET is inside, so nothing else has to be installed.
set -euo pipefail
cd "$(dirname "$0")/../.."
out=artifacts/scanner
rm -rf "$out"
for rid in win-x64 linux-x64; do
  dir="$out/GebetaScan-$rid"
  dotnet publish src/Tools/Gebeta.Scanner -c Release -r "$rid" --self-contained -o "$dir" -v q -nologo -p:DebugType=none -p:GenerateDocumentationFile=false
  cp deploy/scanner/LICENCES.txt "$dir/"
done
cp deploy/scanner/windows/*.cmd "$out/GebetaScan-win-x64/"
python3 -c 'import shutil,sys; shutil.make_archive(sys.argv[1], "zip", sys.argv[2], sys.argv[3])' "$out/GebetaScan-win-x64" "$out" GebetaScan-win-x64
tar -czf "$out/GebetaScan-linux-x64.tar.gz" -C "$out" GebetaScan-linux-x64
ls -lh "$out"/*.zip "$out"/*.gz
