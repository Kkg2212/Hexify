#!/bin/bash
# Makes installers that need nothing else on the other computer.  Usage: scripts/package.sh [osx-arm64 osx-x64 win-x64 source]
# Results go to dist/. Mac disk images can only be made on a Mac.
set -e
cd "$(dirname "$0")/.." && . scripts/env.sh
version=$(sed -nE 's/.*<Version>(.*)<\/Version>.*/\1/p' Directory.Build.props | head -1)
mkdir -p dist
temp_root=${TMPDIR:-/tmp}
work=$(mktemp -d "${temp_root%/}/hexify-package.XXXXXXXX")
trap 'rm -rf "$work"' EXIT
targets=("$@"); [ ${#targets[@]} = 0 ] && targets=(osx-arm64 osx-x64 win-x64 source)

for rid in "${targets[@]}"; do
  case $rid in
    osx-arm64|osx-x64|win-x64|source) ;;
    *) echo "Unknown package target: $rid" >&2; exit 1 ;;
  esac
  if [ "$rid" = source ]; then
    rm -f "dist/Hexify-$version-source.zip"
    zip -qr "dist/Hexify-$version-source.zip" README.md LICENSE .gitignore .github Directory.Build.props Directory.Build.targets Hexify.slnx docs licenses packaging scripts src tests vendor -x '*/bin/*' '*/obj/*' '*.DS_Store' '*/._*' docs/LOCAL.md
    continue
  fi
  out="$work/stage"
  dotnet publish src/Hexify/Hexify.csproj -c Release -r "$rid" --self-contained true -p:DebugType=none -p:DebugSymbols=false --artifacts-path "$work/build" -o "$out/app" -v q -clp:NoSummary
  # The notices must be the ones for the .NET runtime that was just packed.
  runtime=$(sed -nE '/"Microsoft.NETCore.App"/,/version/s/.*"version": "([^"]+)".*/\1/p' "$out/app/Hexify.runtimeconfig.json" | head -1)
  notices="${NUGET_PACKAGES:-$HOME/.nuget/packages}/microsoft.netcore.app.runtime.$rid/$runtime"
  cp "$notices/LICENSE.TXT" "$out/app/licenses/dotnet.txt"; cp "$notices/THIRD-PARTY-NOTICES.TXT" "$out/app/licenses/dotnet-NOTICES.txt"
  case $rid in
    win-*)
      mv "$out/app" "$out/Hexify"; cp packaging/INSTALL-Windows.txt "$out/Hexify/READ ME FIRST.txt"
      rm -f "dist/Hexify-$version-Windows.zip"; (cd "$out" && zip -qr "$OLDPWD/dist/Hexify-$version-Windows.zip" Hexify) ;;
    osx-*)
      # Each disk image targets just one CPU. Thin universal graphics libraries before signing.
      [ "$rid" = osx-arm64 ] && arch=arm64 || arch=x86_64
      for lib in "$out/app/"*.dylib; do
        if [[ $(lipo -archs "$lib") == *" "* ]]; then
          lipo "$lib" -thin "$arch" -output "$lib.thin"
          mv "$lib.thin" "$lib"
        fi
      done
      app="$out/image/Hexify.app/Contents"; mkdir -p "$app/Resources"
      mv "$out/app" "$app/MacOS"; cp packaging/Hexify.icns "$app/Resources/"
      mv "$app/MacOS/licenses" "$app/MacOS/LICENSE" "$app/Resources/"
      sed "s/VERSION/$version/g" packaging/Info.plist > "$app/Info.plist"
      xattr -cr "$out/image/Hexify.app"; codesign --force --deep --sign - "$out/image/Hexify.app" 2>/dev/null; codesign --verify --deep --strict "$out/image/Hexify.app"
      ln -s /Applications "$out/image/Applications"; cp packaging/INSTALL-Mac.txt "$out/image/READ ME FIRST.txt"
      [ "$rid" = osx-arm64 ] && name=AppleSilicon || name=Intel
      rm -f "dist/Hexify-$version-Mac-$name.dmg"; hdiutil create -quiet -volname Hexify -srcfolder "$out/image" -format UDZO "dist/Hexify-$version-Mac-$name.dmg" ;;
  esac
  rm -rf "$work/build" "$out"
done
ls -lh dist
