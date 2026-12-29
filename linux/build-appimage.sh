#!/usr/bin/env bash
# Сборка Lagoon для Linux в AppImage: self-contained публикация + appimagetool.
# Пользователю AppImage не нужен установленный .NET.
set -euo pipefail
cd "$(dirname "$0")"

DOTNET="${DOTNET:-dotnet}"
if ! command -v "$DOTNET" >/dev/null 2>&1; then
    if [ -x "$HOME/workspace/.dotnet/dotnet" ]; then
        DOTNET="$HOME/workspace/.dotnet/dotnet"
        export DOTNET_ROOT="$HOME/workspace/.dotnet"
    else
        echo "Не найден dotnet SDK. Поставьте .NET 8 SDK: https://dotnet.microsoft.com/download" >&2
        exit 1
    fi
fi

echo "==> Публикация self-contained linux-x64"
rm -rf publish AppDir
"$DOTNET" publish Lagoon.Linux/Lagoon.Linux.csproj -c Release -r linux-x64 --self-contained true -o publish

echo "==> Собираю AppDir"
mkdir -p AppDir/usr/bin AppDir/usr/share/metainfo AppDir/usr/share/icons/hicolor/256x256/apps
cp -r publish/. AppDir/usr/bin/
cp Lagoon.Linux/Assets/icon.png AppDir/lagoon.png
cp Lagoon.Linux/Assets/icon.png AppDir/usr/share/icons/hicolor/256x256/apps/lagoon.png
cp packaging/io.github.morstq1.lagoon.metainfo.xml AppDir/usr/share/metainfo/
cat > AppDir/lagoon.desktop <<'EOF'
[Desktop Entry]
Type=Application
Name=Lagoon
Name[ru]=Lagoon
GenericName=Dynamic Island pill
GenericName[ru]=Остров-пилюля Dynamic Island
Comment=Dynamic Island pill for Linux: music, timer, weather and more
Comment[ru]=Остров-пилюля для Linux: музыка, таймер, погода и другое
Exec=Lagoon
Icon=lagoon
Categories=Utility;
Keywords=dynamic island;music;timer;weather;остров;музыка;таймер;погода;
Terminal=false
StartupWMClass=Lagoon
EOF
cat > AppDir/AppRun <<'EOF'
#!/usr/bin/env bash
HERE="$(dirname "$(readlink -f "$0")")"
exec "$HERE/usr/bin/Lagoon" "$@"
EOF
chmod +x AppDir/AppRun AppDir/usr/bin/Lagoon
chmod -R a+rX AppDir

CACHE="${XDG_CACHE_HOME:-$HOME/.cache}/lagoon-linux"
mkdir -p "$CACHE"
TOOL="$CACHE/appimagetool-x86_64.AppImage"
if [ ! -x "$TOOL" ]; then
    echo "==> Скачиваю appimagetool (один раз)"
    curl -L --fail -o "$TOOL" \
        https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-x86_64.AppImage
    chmod +x "$TOOL"
fi

echo "==> Упаковываю AppImage"
# --appimage-extract-and-run: работает и без FUSE (контейнеры, CI)
# runtime кэшируем сами: appimagetool иначе качает его при каждой сборке и виснет без сети
RUNTIME="$CACHE/runtime-x86_64"
if [ ! -s "$RUNTIME" ]; then
    curl -L --fail --max-time 60 -o "$RUNTIME" \
        https://github.com/AppImage/type2-runtime/releases/download/continuous/runtime-x86_64 || rm -f "$RUNTIME"
fi
if [ ! -s "$RUNTIME" ]; then
    # запасной путь: runtime — ELF-префикс самого appimagetool до его squashfs
    # (смещение честно спрашиваем у него самого: поиск магии hsqs даёт ложные совпадения)
    OFF="$("$TOOL" --appimage-offset 2>/dev/null || true)"
    if [ -n "$OFF" ] && [ "$OFF" -gt 0 ] 2>/dev/null; then
        head -c "$OFF" "$TOOL" > "$RUNTIME"
    fi
fi
if [ -s "$RUNTIME" ]; then
    ARCH=x86_64 "$TOOL" --appimage-extract-and-run --runtime-file "$RUNTIME" AppDir Lagoon-x86_64.AppImage
else
    ARCH=x86_64 "$TOOL" --appimage-extract-and-run AppDir Lagoon-x86_64.AppImage
fi
echo "Готово: $(pwd)/Lagoon-x86_64.AppImage"
