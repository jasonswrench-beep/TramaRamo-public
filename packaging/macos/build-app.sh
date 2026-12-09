#!/bin/bash
# Publishes src/TramaRamo.Desktop self-contained for Apple silicon, wraps it in out/TramaRamo.app and signs it
# with the hardened runtime. Notarization and the .dmg are done by .github/workflows/mac-dmg.yml.
#
# Needs: TAG (for example mac-v0.1.0), BUNDLE_ID, MAC_APP_IDENTITY (the full "Developer ID Application: ..." name)
#        and optionally MAC_KEYCHAIN.
# Run from the repository root on a Mac with the .NET 10 SDK.
set -euo pipefail

: "${TAG:?}" "${BUNDLE_ID:?}" "${MAC_APP_IDENTITY:?}"
if ! printf '%s' "$BUNDLE_ID" | grep -Eq '^[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+$'; then echo "Bad bundle id"; exit 1; fi

# Version from the tag: the last x.y.z in it (mac-v0.1.0 -> 0.1.0).
version="$(printf '%s' "$TAG" | grep -Eo '[0-9]+\.[0-9]+\.[0-9]+' | tail -n 1 || true)"
if [ -z "$version" ]; then echo "The tag $TAG has no x.y.z version in it."; exit 1; fi

root="$(pwd)"
here="$root/packaging/macos"
proj="$root/src/TramaRamo.Desktop/TramaRamo.Desktop.csproj"
rid="osx-arm64"
out="$root/out"
work="$root/obj-mac"
rm -rf "$work" "$out"
mkdir -p "$out" "$work"
kcargs=()
if [ -n "${MAC_KEYCHAIN:-}" ]; then kcargs=(--keychain "$MAC_KEYCHAIN"); fi
printf '%s' "$version" > "$out/version.txt"

export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 AVALONIA_TELEMETRY_OPTOUT=1

echo "== Restore ($rid, locked to src/TramaRamo.Desktop/packages.mac.lock.json)"
dotnet restore "$proj" -r "$rid" -p:TramaMacPublish=true --locked-mode \
  --source https://api.nuget.org/v3/index.json 2>&1 | tee "$out/restore.log"

echo "== Publish"
dotnet publish "$proj" --no-restore -c Release -r "$rid" --self-contained true \
  -p:TramaMacPublish=true -p:Version="$version" -p:UseAppHost=true -nr:false \
  -o "$work/publish" 2>&1 | tee "$out/publish.log"

echo "== Bundle"
app="$out/TramaRamo.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp -R "$work/publish/." "$app/Contents/MacOS/"
rm -f "$app/Contents/MacOS/"*.pdb
sed -e "s/@BUNDLE_ID@/$BUNDLE_ID/g" -e "s/@VERSION@/$version/g" "$here/Info.plist" > "$app/Contents/Info.plist"
plutil -lint "$app/Contents/Info.plist"
if [ -f "$here/TramaRamo.icns" ]; then cp "$here/TramaRamo.icns" "$app/Contents/Resources/"; fi
chmod +x "$app/Contents/MacOS/TramaRamo.Desktop"

echo "== Sign (hardened runtime, inside out)"
# Every file inside Contents/MacOS except the main executable, then the main executable and the bundle.
# codesign treats each file in Contents/MacOS as code, so the .NET .dll and .json files need their own signature
# (kept in extended attributes) too; signing only the Mach-O files fails with "code object is not signed at all".
while IFS= read -r -d '' f; do
  if [ "$f" != "$app/Contents/MacOS/TramaRamo.Desktop" ]; then
    codesign --force --timestamp --options runtime "${kcargs[@]}" --sign "$MAC_APP_IDENTITY" "$f"
  fi
done < <(find "$app/Contents/MacOS" -type f -print0)
codesign --force --timestamp --options runtime "${kcargs[@]}" --entitlements "$here/entitlements.plist" \
  --sign "$MAC_APP_IDENTITY" "$app/Contents/MacOS/TramaRamo.Desktop"
codesign --force --timestamp --options runtime "${kcargs[@]}" --entitlements "$here/entitlements.plist" \
  --sign "$MAC_APP_IDENTITY" "$app"
codesign --verify --deep --strict --verbose=2 "$app"
echo "Built and signed $app ($version)"
