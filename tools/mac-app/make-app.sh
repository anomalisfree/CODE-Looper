#!/bin/bash
# Makes CODE Looper.app for macOS and a zip of it to hand out (docs/dev/mac-port.md, step 4).
#
#   tools/mac-app/make-app.sh [--rid osx-arm64|osx-x64] [--version 2.0.0-preview.1]
#
# Out: dist/<rid>/CODE Looper.app and dist/CodeLooper-<version>-mac-<arm64|x64>.zip. The version defaults to the
# one in src/CodeLooper.Desktop/CodeLooper.Desktop.csproj.
#
# The app carries its own .NET (nothing to install) and is published as one file, so Contents/MacOS holds only
# code: the app and its native libraries. The signature then lives in the bundle's own files and survives any
# unzip tool. Signed ad hoc: without a paid Apple Developer ID there is no notarization, and macOS blocks a
# downloaded copy until the user allows it in System Settings → Privacy & Security → Open Anyway.
set -euo pipefail

rid=osx-arm64
version=
while [ $# -gt 0 ]; do
  case "$1" in
    --rid) rid=$2; shift 2 ;;
    --version) version=$2; shift 2 ;;
    *) echo "usage: $0 [--rid osx-arm64|osx-x64] [--version X.Y.Z[-suffix]]" >&2; exit 2 ;;
  esac
done
case "$rid" in
  osx-arm64) arch=arm64 ;;
  osx-x64) arch=x86_64 ;;
  *) echo "unknown runtime $rid (osx-arm64 or osx-x64)" >&2; exit 2 ;;
esac

here=$(cd "$(dirname "$0")" && pwd)
repo=$(cd "$here/../.." && pwd)
project="$repo/src/CodeLooper.Desktop/CodeLooper.Desktop.csproj"
[ -n "$version" ] || version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$project" | head -1)
short=${version%%-*} # macOS wants plain numbers: 2.0.0-preview.1 → 2.0.0

dist="$repo/dist"
publish="$dist/publish-$rid"
app="$dist/$rid/CODE Looper.app"
zip="$dist/CodeLooper-$version-mac-${rid#osx-}.zip"
rm -rf "$publish" "$app" "$zip"

echo "== publish $version for $rid"
dotnet publish "$project" -c Release -r "$rid" --self-contained true -p:Version="$version" \
  -p:PublishSingleFile=true -p:DebugType=embedded -o "$publish"

echo "== bundle"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
for f in "$publish"/*; do
  name=$(basename "$f")
  case "$name" in
    CodeLooper.Desktop) cp "$f" "$app/Contents/MacOS/CodeLooper" ;;
    *.dylib) cp "$f" "$app/Contents/MacOS/" ;;
    Melanchall_DryWetMidi_Native*.dll) ;; # DryWetMIDI's Windows libraries, copied on every system
    *) echo "unexpected file in the publish output: $name" >&2; exit 1 ;;
  esac
done
for f in "$app/Contents/MacOS"/*; do
  lipo "$f" -verify_arch "$arch" || { echo "$(basename "$f") has no $arch code" >&2; exit 1; }
done

# The oldest macOS the app runs on: the newest any of its binaries asks for.
minos=$(for f in "$app/Contents/MacOS"/*; do
          otool -arch "$arch" -l "$f" |
            awk '$1 == "minos" { print $2 } /LC_VERSION_MIN_MACOSX/ { v = 1 } v && $1 == "version" { print $2; v = 0 }'
        done | sort -t. -k1,1n -k2,2n -k3,3n | tail -1)
sed -e "s/@VERSION@/$short/g" -e "s/@MINOS@/$minos/g" "$here/Info.plist" > "$app/Contents/Info.plist"
plutil -lint -s "$app/Contents/Info.plist"

echo "== sign ad hoc"
xattr -cr "$app"
for f in "$app/Contents/MacOS"/*.dylib; do codesign --force --sign - --timestamp=none "$f"; done
codesign --force --sign - --timestamp=none "$app"
codesign --verify --deep --strict "$app"

echo "== zip"
ditto -c -k --sequesterRsrc --keepParent "$app" "$zip"

echo "CODE Looper $version for $rid, macOS $minos or newer"
echo "  $app ($(du -sh "$app" | cut -f1))"
echo "  $zip ($(du -h "$zip" | cut -f1))"
