#!/usr/bin/env python3
"""Post the Lagoon promo video to @Lagoon1sland via @lagoonhelp_bot (sendVideo)."""
import sys

sys.path.insert(0, "/home/hatch/workspace/custom-connectors/custom.telegram/bin")
import telegram as tg  # noqa: E402

VIDEO = "/home/hatch/workspace/lagoon/media-generation-lagoon-promo-creator-0-5750557b-834d-4cb2-85eb-7d458e8b435e.mp4"
CAPTION = (
    "Lagoon Island — Dynamic Island для Windows.\n"
    "Пилюля сверху экрана: музыка, таймер, погода, управление. Бесплатно, open source.\n\n"
    "Скачать: https://github.com/morstq1/lagoon-island/releases/tag/v2.1.1"
)

result = tg.post_multipart(
    "sendVideo",
    {"chat_id": "@Lagoon1sland", "caption": CAPTION, "supports_streaming": "true"},
    {"video": VIDEO},
)
print(result)
