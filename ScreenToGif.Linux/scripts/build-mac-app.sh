#!/usr/bin/env bash
# Builds a self-contained ScreenToGif.app and a disk image, for this Mac's processor unless ARCH is arm64 or x64.
set -euo pipefail

repo_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)
output_dir="$repo_dir/artifacts/macos"
version=$(sed -n 's/.*<Version>\([^<]*\)<\/Version>.*/\1/p' "$repo_dir/Directory.Build.props")
arch=${ARCH:-$([ "$(uname -m)" = arm64 ] && echo arm64 || echo x64)}

mkdir -p "$output_dir"
work_dir=$(mktemp -d "$output_dir/build.XXXXXX")
trap 'rm -rf -- "$work_dir"' EXIT
contents="$work_dir/image/ScreenToGif.app/Contents"
mkdir -p "$contents/MacOS" "$contents/Resources" "$work_dir/icon.iconset"

"${DOTNET:-dotnet}" publish "$repo_dir/ScreenToGif.Linux/ScreenToGif.Linux.csproj" \
    --configuration Release --runtime "osx-$arch" --self-contained true \
    -p:PublishSingleFile=true -p:DebugType=none --artifacts-path "$work_dir/obj" --output "$work_dir/publish"
cp "$work_dir/publish/ScreenToGif.Linux" "$contents/MacOS/ScreenToGif"
cp "$work_dir/publish/"*.dylib "$contents/MacOS/"
cp "$repo_dir/LICENSE.txt" "$contents/Resources/"

logo="$repo_dir/ScreenToGif.Linux/Resources/screentogif.png"
for size in 16 32 128 256; do
    sips -z $size $size "$logo" --out "$work_dir/icon.iconset/icon_${size}x${size}.png" >/dev/null
    [ $size = 256 ] || sips -z $((size * 2)) $((size * 2)) "$logo" --out "$work_dir/icon.iconset/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil --convert icns --output "$contents/Resources/ScreenToGif.icns" "$work_dir/icon.iconset"

cat > "$contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleIdentifier</key><string>io.screentogif.ScreenToGif</string>
    <key>CFBundleName</key><string>ScreenToGif</string>
    <key>CFBundleExecutable</key><string>ScreenToGif</string>
    <key>CFBundleIconFile</key><string>ScreenToGif</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleShortVersionString</key><string>$version</string>
    <key>CFBundleVersion</key><string>$version</string>
    <key>LSMinimumSystemVersion</key><string>14.0</string>
    <key>LSApplicationCategoryType</key><string>public.app-category.video</string>
    <key>NSHighResolutionCapable</key><true/>
    <key>NSCameraUsageDescription</key><string>ScreenToGif shows and records your camera in the Webcam recorder.</string>
</dict>
</plist>
EOF

# Without SIGN_IDENTITY the signature is ad hoc: it runs on this Mac only, and macOS asks for the
# recording permissions again after every build. A release needs a Developer ID and notarization.
codesign --force --sign "${SIGN_IDENTITY:--}" "$contents/MacOS/"*.dylib "$contents/.."
codesign --verify --strict --deep "$contents/.."

ln -s /Applications "$work_dir/image/Applications"
image="$output_dir/ScreenToGif-$version-$arch.dmg"
hdiutil create -quiet -ov -volname ScreenToGif -srcfolder "$work_dir/image" -format UDZO "$image"
rm -rf "$output_dir/ScreenToGif.app"
mv "$work_dir/image/ScreenToGif.app" "$output_dir/"
echo "Built $output_dir/ScreenToGif.app and $image"
