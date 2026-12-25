#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
root=$PWD
work=$(mktemp -d)
mkdir -p .build
case "$(uname -s)-$(uname -m)" in
  Darwin-arm64) rid=osx-arm64; name=macOS-arm64 ;;
  Darwin-x86_64) rid=osx-x64; name=macOS-x64 ;;
  Linux-x86_64) rid=linux-x64; name=Linux-x64 ;;
  *) echo "Unsupported build host"; exit 1 ;;
esac
out="$work/GameNotes"
publish=()
if [[ $rid == osx-* ]]; then
    export MACOSX_DEPLOYMENT_TARGET=14.0
    publish=(-p:PublishSingleFile=true)
    bundle="$work/GameNotes.app/Contents"
    out="$bundle/MacOS"
    mkdir -p "$bundle/Resources"
    cp desktop/Info.plist "$bundle"
fi
mkdir -p "$out/Whisper"
fetch() {
    curl -fsSL --retry 4 --retry-delay 3 --proto '=https' "$1" -o "$work/$2"
    (cd "$work" && echo "$3  $2" | shasum -a 256 -c -)
}
fetch https://raw.githubusercontent.com/mackron/miniaudio/0.11.23/miniaudio.h miniaudio.h 7e4f3f13c8fe66df2080ac3dd12a89193e3c2463cb7f067c798abd7331cd8ee6
fetch https://codeload.github.com/ggml-org/whisper.cpp/tar.gz/refs/tags/b5907 whisper.tar.gz 6896da37782405144d9c26160d51bac9eca265dfe6b15c744b25342aa46fd56b
# Reuse only the language data from the published archive. Never run its binaries.
fetch https://github.com/nfoerster/gamenotes/releases/download/v1.1.1/GameNotes-Windows-x64.zip models.zip d18be62e22ef16aeabbb3fade88551c6dbbe379d457afc5ecda1fdba6325fdf5
unzip -q "$work/models.zip" 'vosk-model-*/*' 'Whisper/ggml-small-q5_1.bin' -d "$out"
(cd "$out" && grep -E '  (vosk-model-|Whisper/ggml-small)' "$root/runtime.sha256" | tr -d '\r' | shasum -a 256 -c -)
cp app/Whisper/*license.txt "$out/Whisper/"
cp app/Studio.py app/Apache-2.0.txt app/ThirdParty.txt desktop/README.md "$out/"
dotnet publish desktop/GameNotes.csproj -c Release -r "$rid" --self-contained true "${publish[@]}" -o "$out"
nuget=${NUGET_PACKAGES:-"$HOME/.nuget/packages"}
cp desktop/Notices.md "$out/Notices.txt"
for component in skiasharp harfbuzzsharp "microsoft.netcore.app.runtime.$rid"; do
    for notice in "$nuget/$component"/*/*.txt; do
        if [[ -f $notice ]]; then
            printf '\n\n%s / %s\n\n' "$component" "$(basename "$notice")" >> "$out/Notices.txt"
            cat "$notice" >> "$out/Notices.txt"
        fi
    done
done
cc -O2 -fPIC -I"$work" -c desktop/audio.c -o "$work/audio.o"
if [[ $rid == osx-* ]]; then
    fetch https://files.pythonhosted.org/packages/44/19/5e8299237bc2005c3d155d3b48adba6fd6484465ad5c970302fc1d37947d/vosk-0.3.44-py3-none-macosx_10_6_universal2.whl vosk.whl 029d0b3d6a5cff874c575b8a5814a4cccfb37608cff52e846c02a8c67a882801
    unzip -p "$work/vosk.whl" vosk/libvosk.dyld > "$out/libvosk.dylib"
    clang -O2 -fobjc-arc -dynamiclib "$work/audio.o" desktop/mac.m -framework AppKit -framework Carbon -framework AVFoundation -framework CoreAudio -framework AudioToolbox -o "$out/libgnplatform.dylib"
    mkdir "$work/GameNotes.iconset"
    for size in 16 32 128 256 512; do
        for scale in 1 2; do
            suffix=''; if [[ $scale == 2 ]]; then suffix=@2x; fi
            sips -s format png -z "$((size*scale))" "$((size*scale))" src/GameNotes.ico --out "$work/GameNotes.iconset/icon_${size}x${size}${suffix}.png" >/dev/null
        done
    done
    iconutil -c icns "$work/GameNotes.iconset" -o "$bundle/Resources/GameNotes.icns"
else
    fetch https://files.pythonhosted.org/packages/fc/ca/83398cfcd557360a3d7b2d732aee1c5f6999f68618d1645f38d53e14c9ff/vosk-0.3.45-py3-none-manylinux_2_12_x86_64.manylinux2010_x86_64.whl vosk.whl 25e025093c4399d7278f543568ed8cc5460ac3a4bf48c23673ace1e25d26619f
    unzip -p "$work/vosk.whl" vosk/libvosk.so > "$out/libvosk.so"
    cc -O2 -fPIC -shared "$work/audio.o" desktop/linux.c -lX11 -lpng -ldl -lpthread -lm -o "$out/libgnplatform.so"
fi
tar -xzf "$work/whisper.tar.gz" -C "$work"
source_dir="$work/whisper.cpp-b5907"
cmake -S "$source_dir" -B "$work/whisper" -DCMAKE_BUILD_TYPE=Release \
  -DBUILD_SHARED_LIBS=OFF -DGGML_NATIVE=OFF -DGGML_METAL=OFF -DGGML_OPENMP=OFF \
  -DWHISPER_BUILD_TESTS=OFF -DWHISPER_BUILD_SERVER=OFF -DWHISPER_BUILD_EXAMPLES=ON
cmake --build "$work/whisper" --target whisper-cli --parallel 3
cp "$work/whisper/bin/whisper-cli" "$out/Whisper/"
chmod +x "$out/GameNotes" "$out/Whisper/whisper-cli"
if [[ $rid == osx-* ]]; then
    # Keep data outside Contents/MacOS. Apple treats folders there as nested code.
    mv "$out/Whisper/whisper-cli" "$out/"
    mv "$out"/vosk-model-* "$out/Whisper" "$out/Studio.py" "$out"/*.txt "$out/README.md" "$bundle/Resources/"
    for lib in "$out"/*.dylib "$out/whisper-cli"; do
        codesign --force --sign - "$lib"
    done
    codesign --force --sign - "$work/GameNotes.app"
    codesign --verify --deep --strict "$work/GameNotes.app"
    "$out/GameNotes" --test "$source_dir/samples/jfk.wav"
    "$out/GameNotes" --test-ui
    archive="GameNotes-$name.zip"
    ditto -c -k --keepParent "$work/GameNotes.app" ".build/$archive"
else
    GN_TEST_X11=1 xvfb-run -a "$out/GameNotes" --test "$source_dir/samples/jfk.wav"
    xvfb-run -a "$out/GameNotes" --test-ui
    archive="GameNotes-$name.tar.gz"
    tar -C "$work" -czf ".build/$archive" GameNotes
fi
(cd .build && shasum -a 256 "$archive" > "$archive.sha256")
echo "Verified .build/$archive"
