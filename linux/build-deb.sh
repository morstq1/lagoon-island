#!/usr/bin/env bash
# Собирает .deb пакет Lagoon для Debian/Ubuntu из готового publish/
# (self-contained .NET/Avalonia, x86-64). Результат: dist/lagoon_<версия>_amd64.deb
set -euo pipefail
cd "$(dirname "$0")"

VERSION="$(grep -oP '(?<=<Version>)[^<]+' Lagoon.Linux/Lagoon.Linux.csproj | head -1)"
ARCH=amd64
PKG="lagoon_${VERSION}_${ARCH}"
STAGE="dist/${PKG}"

[ -x publish/Lagoon ] || { echo "Нет publish/Lagoon — сначала собери publish" >&2; exit 1; }

rm -rf "$STAGE"
mkdir -p "$STAGE/DEBIAN" \
         "$STAGE/opt/lagoon" \
         "$STAGE/usr/bin" \
         "$STAGE/usr/share/applications" \
         "$STAGE/usr/share/icons/hicolor/256x256/apps" \
         "$STAGE/usr/share/metainfo" \
         "$STAGE/usr/share/doc/lagoon"

# Приложение (без отладочных .pdb)
cp -a --no-preserve=ownership publish/. "$STAGE/opt/lagoon/"
find "$STAGE/opt/lagoon" -name '*.pdb' -delete
chmod 755 "$STAGE/opt/lagoon/Lagoon"

ln -s /opt/lagoon/Lagoon "$STAGE/usr/bin/lagoon"

cat > "$STAGE/usr/share/applications/lagoon.desktop" <<'EOF'
[Desktop Entry]
Type=Application
Name=Lagoon
Name[ru]=Lagoon
GenericName=Dynamic Island pill
GenericName[ru]=Остров-пилюля Dynamic Island
Comment=Dynamic Island pill for Linux: music, timer, weather and more
Comment[ru]=Остров-пилюля для Linux: музыка, таймер, погода и другое
Exec=lagoon
Icon=lagoon
Categories=Utility;
Keywords=dynamic island;music;timer;weather;остров;музыка;таймер;погода;
Terminal=false
StartupWMClass=Lagoon
EOF

cp Lagoon.Linux/Assets/icon.png "$STAGE/usr/share/icons/hicolor/256x256/apps/lagoon.png"
# AppStream metainfo: без него Центр приложений Ubuntu показывает серый круг,
# «Неизвестный издатель», лицензию unknown и русское описание как «????»
cp packaging/io.github.morstq1.lagoon.metainfo.xml "$STAGE/usr/share/metainfo/"
cp Lagoon.Linux/LICENSE "$STAGE/usr/share/doc/lagoon/copyright"

INSTALLED_KB="$(du -sk "$STAGE" | cut -f1)"
cat > "$STAGE/DEBIAN/control" <<EOF
Package: lagoon
Version: ${VERSION}
Section: utils
Priority: optional
Architecture: ${ARCH}
Maintainer: morstq
Installed-Size: ${INSTALLED_KB}
Depends: libc6, libstdc++6, libgcc-s1, libfontconfig1, libx11-6, libice6, libsm6, libxcursor1, libxext6, libxi6, libxrandr2, libgl1, libssl3 | libssl3t64
Recommends: libgtk-3-0
Homepage: https://github.com/morstq1/lagoon-island
Description: Lagoon — Dynamic Island-пилюля для Linux
 Остров-пилюля сверху экрана: музыка с текстами, таймер, погода,
 пункт управления, скриншоты и OCR, командная строка, автораскладка,
 темы и персонажи. Бесплатно, открытый код под лицензией MIT.
 .
 Dynamic Island pill for Linux: music with lyrics, timer, weather,
 control centre, screenshots and OCR, command bar, layout switching,
 themes and characters. Free and open source (MIT).
EOF

find "$STAGE" -type d -exec chmod 755 {} +
chmod -R a+rX "$STAGE"

mkdir -p dist
dpkg-deb --root-owner-group --build "$STAGE" "dist/${PKG}.deb"
echo "Готово: dist/${PKG}.deb"
sha256sum "dist/${PKG}.deb"
