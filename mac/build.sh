#!/bin/bash
# Builds "Crab Fight.app" and CrabFight.dmg for Intel and Apple silicon Macs.
# Needs the .NET 10 SDK and Apple's command line tools.
set -euo pipefail
cd "$(dirname "$0")"
OUT=build
APP="$OUT/Crab Fight.app"
LEAST=14.0
rm -rf "$OUT"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Frameworks" "$APP/Contents/Resources"

for cpu in arm64 x64; do
  dotnet publish core/CrabCore.csproj -c Release -r "osx-$cpu" -o "$OUT/$cpu" --nologo -v quiet
done
LIB="$APP/Contents/Frameworks/libcrab.dylib"
lipo -create "$OUT/arm64/CrabCore.dylib" "$OUT/x64/CrabCore.dylib" -output "$LIB"
install_name_tool -id @rpath/libcrab.dylib "$LIB"

for cpu in arm64 x86_64; do
  swiftc -O -swift-version 5 -target "$cpu-apple-macos$LEAST" -import-objc-header crab.h main.swift check.swift "$LIB" \
    -Xlinker -rpath -Xlinker @executable_path/../Frameworks -o "$OUT/app-$cpu"
done
lipo -create "$OUT/app-arm64" "$OUT/app-x86_64" -output "$APP/Contents/MacOS/Crab Fight"

cp Info.plist "$APP/Contents/"
cp ../src/starter.dat "$APP/Contents/Resources/"
# Signed only for itself: Apple silicon runs nothing unsigned, and a certificate costs money.
codesign --force --sign - "$LIB"
codesign --force --sign - "$APP"

mkdir "$OUT/Crab.iconset"
for size in 16 32 128 256 512; do
  "$APP/Contents/MacOS/Crab Fight" --icon $size "$OUT/Crab.iconset/icon_${size}x$size.png"
  "$APP/Contents/MacOS/Crab Fight" --icon $((size * 2)) "$OUT/Crab.iconset/icon_${size}x$size@2x.png"
done
iconutil -c icns "$OUT/Crab.iconset" -o "$APP/Contents/Resources/Crab.icns"
codesign --force --sign - "$APP"
codesign --verify --deep --strict "$APP"

mkdir "$OUT/disk"
cp -R "$APP" "$OUT/disk/"
ln -s /Applications "$OUT/disk/Applications"
hdiutil create -volname "Crab Fight" -srcfolder "$OUT/disk" -format UDZO -ov -quiet "$OUT/CrabFight.dmg"
ls -lh "$OUT/CrabFight.dmg"
