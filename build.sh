#!/bin/zsh
# Builds "dist/Voice Flow.app". Needs only Apple's Command Line Tools.
set -e
cd "${0:A:h}"
source support/signing.sh
find_key
swift build -c release
app="dist/Voice Flow.app"
rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp .build/release/VoiceFlow "$app/Contents/MacOS/"
cp support/Info.plist "$app/Contents/"
[[ -z "$VERSION" ]] || /usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $VERSION" "$app/Contents/Info.plist"
/usr/libexec/PlistBuddy -c "Set :CFBundleVersion $(date -u +%Y%m%d.%H%M)" "$app/Contents/Info.plist"
if [[ ! -f .build/AppIcon.icns || support/icon.swift -nt .build/AppIcon.icns ]]; then
  swift support/icon.swift .build/AppIcon.iconset
  iconutil -c icns .build/AppIcon.iconset -o .build/AppIcon.icns
fi
cp .build/AppIcon.icns "$app/Contents/Resources/"
codesign --force --sign "${sign_with[@]}" "$app"
codesign --verify --strict "$app"
echo "Built $PWD/$app"

# Hand it to the installed app, which offers it as an update.
updates="$HOME/Library/Application Support/VoiceFlow/Update"
mkdir -p "$updates"
rm -rf "$updates/Voice Flow.app" "$updates/incoming"
ditto "$app" "$updates/incoming"
mv "$updates/incoming" "$updates/Voice Flow.app"
echo "Ready to install from Voice Flow > Settings > Updates"
