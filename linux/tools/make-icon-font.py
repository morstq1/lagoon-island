#!/usr/bin/env python3
"""Lagoon Icons: Segoe Fluent Icons PUA-коды (E700–F8FF), которыми написан
Windows-интерфейс, на Linux рендерятся тофу — Segoe нет. Этот скрипт собирает
свободный шрифт, где те же PUA-коды указывают на ближайшие по смыслу глифы
DejaVu Sans + Noto Sans Symbols 2 (оба свободные; лицензии — в README).
Интерфейс и код не меняются: меняется только шрифт IconFont.

Нужны системные DejaVuSans.ttf и NotoSansSymbols2-Regular.ttf и fontTools.
Запуск: python3 tools/make-icon-font.py
Результат: Lagoon.Linux/Assets/LagoonIcons.ttf
"""
import os
import subprocess
import sys
import tempfile

from fontTools.ttLib import TTFont
from fontTools.ttLib.scaleUpem import scale_upem

# Segoe PUA -> ближайший свободный глиф (смысл сверен по местам использования)
MAP = {
    0xE701: "≋",   # Wi-Fi
    0xE702: "B",   # Bluetooth (руна)
    0xE705: "🛡",   # VPN
    0xE706: "☀",   # погода
    0xE708: "☾",   # сон / луна
    0xE709: "✈",   # режим полёта
    0xE70B: "✎",   # заметки
    0xE70D: "∨",   # шеврон вниз
    0xE70E: "∧",   # шеврон вверх
    0xE70F: "✎",   # изменить
    0xE710: "+",   # добавить
    0xE711: "✕",   # отмена / стоп
    0xE713: "⚙",   # настройки
    0xE714: "●",   # запись экрана
    0xE717: "☎",   # на телефон
    0xE718: "⚑",   # закрепить
    0xE71A: "⏹",   # стоп записи
    0xE71B: "⛓",   # ссылка
    0xE71D: "⊞",   # приложения
    0xE720: "🎙",   # микрофон
    0xE721: "🔍",   # поиск
    0xE722: "📷",   # снимок
    0xE728: "♡",   # нравится
    0xE72B: "⬅",   # назад
    0xE72C: "↻",   # обновить
    0xE72D: "📤",   # поделиться
    0xE72E: "🔒",   # блокировка / пароли
    0xE736: "☰",   # режим чтения
    0xE738: "−",   # минус
    0xE73E: "✓",   # галочка
    0xE73F: "↙",   # свернуть
    0xE740: "↗",   # развернуть
    0xE74A: "⬆",   # вверх
    0xE74B: "⬇",   # вниз
    0xE74D: "🗑",   # удалить
    0xE74E: "▣",   # сохранить
    0xE74F: "🔇",   # без звука
    0xE750: "⌫",   # backspace
    0xE753: "☁",   # облако / погода-виджет
    0xE756: "⌘",   # команда
    0xE75C: "✧",   # чистый текст
    0xE762: "☑",   # список дел
    0xE765: "⌨",   # клавиатура
    0xE767: "🔊",   # громкость
    0xE768: "▶",   # играть
    0xE769: "⏸",   # пауза
    0xE76C: "›",   # следующее фото
    0xE76D: "✎",   # ручка
    0xE774: "◎",   # перевод / глобус
    0xE777: "↻",   # перезагрузка
    0xE77B: "☺",   # персонаж / человек
    0xE77F: "📋",   # буфер обмена
    0xE783: "⚠",   # ошибка
    0xE787: "▦",   # календарь
    0xE789: "★",   # обновление
    0xE790: "◐",   # тема
    0xE793: "☀",   # яркость / тема
    0xE7A7: "↩",   # вернуть
    0xE7A8: "✂",   # область / обрезка
    0xE7B3: "👁",   # показать пароль
    0xE7B8: "📥",   # на полку
    0xE7BA: "ℹ",   # информация
    0xE7C1: "⏲",   # помодоро
    0xE7C8: "⏺",   # запись
    0xE7E6: "✎",   # маркер
    0xE7E8: "⏻",   # выключение
    0xE7F4: "🖥",   # монитор / видеокарта
    0xE7F5: "🎮",   # игровой режим
    0xE7F6: "🎧",   # наушники / звонок
    0xE7FC: "🖥",   # система
    0xE80F: "⌂",   # главная / умный дом
    0xE823: "⏱",   # таймер
    0xE83F: "▭",   # батарея
    0xE84A: "⇪",   # Caps Lock
    0xE859: "▭",   # экономия батареи
    0xE892: "⏮",   # предыдущий трек
    0xE893: "⏭",   # следующий трек
    0xE895: "⬇",   # прогресс загрузки
    0xE896: "⬇",   # скачать
    0xE898: "⬆",   # загрузить сюда
    0xE8A5: "▤",   # документ / пересказ
    0xE8A7: "↗",   # открыть снаружи
    0xE8A9: "⊞",   # виджеты
    0xE8AB: "⇄",   # переключить
    0xE8B0: "🖱",   # мышь
    0xE8B7: "▭",   # папка
    0xE8B8: "🔍",   # текст с картинки
    0xE8BB: "✕",   # закрыть
    0xE8BD: "☰",   # чат
    0xE8C8: "❐",   # копировать
    0xE8D2: "🔍",   # текст с экрана
    0xE8D6: "♪",   # музыка
    0xE8DA: "▭",   # открыть папку
    0xE8E3: "◎",   # по центру
    0xE8E5: "⚑",   # перетащить файл
    0xE8ED: "↻",   # повтор трека
    0xE8EE: "↻",   # повтор
    0xE8EF: "=",   # калькулятор
    0xE8FC: "⊞",   # приложение
    0xE909: "◎",   # мировое время
    0xE916: "⏱",   # секундомер
    0xE91B: "🖼",   # фото
    0xE93E: "📻",   # радио
    0xE945: "⚡",   # быстрые действия
    0xE946: "ℹ",   # информация
    0xE950: "▣",   # процессор
    0xE95E: "○",   # вода
    0xE962: "🖱",   # колесо мыши
    0xE964: "▤",   # память
    0xE993: "🔈",   # тихо
    0xE994: "🔉",   # средне
    0xE995: "🔊",   # громко
    0xE9D9: "📊",   # диспетчер задач
    0xE9E9: "🎚",   # эквалайзер
    0xEA8F: "♪",   # напоминание
    0xEB51: "♡",   # лайк (пустое сердце)
    0xEB52: "♥",   # лайк (полное)
    0xEB9F: "🖼",   # картинка
    0xEC54: "🔇",   # микрофон выключен
    0xED14: "▦",   # QR-код
    0xED1A: "👁",   # скрыть пароль
    0xEDA2: "▭",   # диск
    0xEF3C: "○",   # пипетка
    0xF012: "▦",   # ZIP
    0xF406: "✂",   # область
    0xF781: "🔇",   # микрофон выключен (звонок)
}

DEJAVU = "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"
SYMBOLS2 = "/usr/share/fonts/truetype/noto/NotoSansSymbols2-Regular.ttf"
OUT = os.path.join(os.path.dirname(__file__), "..", "Lagoon.Linux", "Assets", "LagoonIcons.ttf")


def subset(src, dst, unicodes):
    subprocess.run(
        [sys.executable, "-m", "fontTools.subset", src, f"--output-file={dst}",
         f"--unicodes={unicodes}", "--layout-features=",
         "--drop-tables+=MATH,GSUB,GPOS,GDEF"],
        check=True, capture_output=True)


def main():
    with tempfile.TemporaryDirectory() as tmp:
        dejavu = os.path.join(tmp, "dejavu.ttf")
        symbols = os.path.join(tmp, "symbols.ttf")
        subset(DEJAVU, dejavu, "U+0020-007E,U+16D2,U+2000-2BFF")
        subset(SYMBOLS2, symbols, "U+2000-2BFF,U+1F000-1FAFF")
        font = TTFont(symbols)
        scale_upem(font, 2048)
        font.save(symbols)
        subprocess.run([sys.executable, "-m", "fontTools.merge", dejavu, symbols],
                       check=True, cwd=tmp, capture_output=True)
        merged = TTFont(os.path.join(tmp, "merged.ttf"))

    cmap = merged.getBestCmap()
    missing = []
    for pua, char in MAP.items():
        glyph = cmap.get(ord(char))
        if glyph is None:
            missing.append((pua, char))
            continue
        for table in merged["cmap"].tables:
            if table.isUnicode():
                table.cmap[pua] = glyph
    if missing:
        print("нет глифов для:", ", ".join(f"{p:04X}->{c}" for p, c in missing))

    # имя семейства Lagoon Icons
    name = merged["name"]
    for nid, value in [(1, "Lagoon Icons"), (2, "Regular"), (4, "Lagoon Icons"),
                       (6, "LagoonIcons"), (16, "Lagoon Icons"), (17, "Regular")]:
        name.setName(value, nid, 3, 1, 0x409)
        name.setName(value, nid, 1, 0, 0)
    merged["head"].macStyle = 0
    merged["OS/2"].usWinAscent = max(merged["OS/2"].usWinAscent, 1901)
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    merged.save(OUT)
    print(f"{OUT}: {os.path.getsize(OUT)} bytes, {len(MAP) - len(missing)}/{len(MAP)} глифов")


if __name__ == "__main__":
    main()
