#!/usr/bin/env python3
"""Draws the app icon: a flat 2D sports sedan from behind on a night road.

Writes the two layers of the Android adaptive icon, and square and round versions that combine
them, into the Unity project. Needs rsvg-convert. The shapes sit inside the adaptive icon's safe
circle (radius 313 of 1024), so no launcher mask cuts into the car.
"""
import subprocess
from pathlib import Path

OUT = Path(__file__).resolve().parents[2] / "CarGame/Assets/_Game/Art/Icon"
SIZE = 1024


def background():
    windows = []
    # Two blocks of towers with lit windows, in a fixed pattern.
    for x, top, width in ((150, 250, 110), (275, 320, 80), (670, 300, 90), (775, 215, 115)):
        windows.append(f'<rect x="{x}" y="{top}" width="{width}" height="{470 - top}" fill="#120d24"/>')
        for row in range(top + 20, 450, 34):
            for column, wx in enumerate(range(x + 16, x + width - 20, 30)):
                if (row // 34 + column * 3 + x // 10) % 4:
                    windows.append(f'<rect x="{wx}" y="{row}" width="16" height="14" fill="#ffc45a" opacity="0.85"/>')
    return f'''
    <defs>
      <linearGradient id="sky" x1="0" y1="0" x2="0" y2="1">
        <stop offset="0" stop-color="#0b0a1f"/><stop offset="0.75" stop-color="#4a1850"/>
        <stop offset="1" stop-color="#c2366b"/>
      </linearGradient>
    </defs>
    <rect width="1024" height="470" fill="url(#sky)"/>
    {"".join(windows)}
    <rect y="470" width="1024" height="554" fill="#17151d"/>
    <path d="M470 470 L40 1024 M554 470 L984 1024" stroke="#ffb02e" stroke-width="22" fill="none"/>
    <path d="M492 470 L330 1024 M532 470 L694 1024" stroke="#ece6d8" stroke-width="14" stroke-dasharray="70 60" fill="none"/>
    <rect y="462" width="1024" height="12" fill="#ff7a59"/>
    '''


def car():
    # Scaled about the middle of the canvas, to stay inside the safe circle and show some road.
    return '<g transform="translate(512 524) scale(0.84) translate(-512 -545)">' + '''
    <defs>
      <radialGradient id="glow"><stop offset="0" stop-color="#ff2a2a" stop-opacity="0.85"/>
        <stop offset="1" stop-color="#ff2a2a" stop-opacity="0"/></radialGradient>
      <linearGradient id="paint" x1="0" y1="0" x2="0" y2="1">
        <stop offset="0" stop-color="#3f8dff"/><stop offset="1" stop-color="#153f9c"/>
      </linearGradient>
    </defs>
    <ellipse cx="512" cy="742" rx="262" ry="30" fill="#000" opacity="0.55"/>
    <g stroke="#070912" stroke-width="14" stroke-linejoin="round">
      <rect x="278" y="650" width="96" height="94" rx="26" fill="#0c0d12"/>
      <rect x="650" y="650" width="96" height="94" rx="26" fill="#0c0d12"/>
      <path d="M352 505 L408 372 Q420 348 450 346 L574 346 Q604 348 616 372 L672 505 Z" fill="url(#paint)"/>
      <path d="M392 496 L434 395 Q441 382 458 381 L566 381 Q583 382 590 395 L632 496 Z" fill="#121a33"/>
      <path d="M342 490 L296 482 Q276 484 278 502 L282 514 L340 518 Z" fill="#2a66cf"/>
      <path d="M682 490 L728 482 Q748 484 746 502 L742 514 L684 518 Z" fill="#2a66cf"/>
      <path d="M262 566 Q270 505 340 495 L684 495 Q754 505 762 566 L766 650 Q764 696 718 700 L306 700 Q260 696 258 650 Z" fill="url(#paint)"/>
      <path d="M300 656 L724 656 L706 700 L318 700 Z" fill="#101426"/>
    </g>
    <path d="M420 392 L470 392 L430 486 L404 486 Z" fill="#7fb4ff" opacity="0.35"/>
    <ellipse cx="344" cy="568" rx="120" ry="62" fill="url(#glow)"/>
    <ellipse cx="680" cy="568" rx="120" ry="62" fill="url(#glow)"/>
    <rect x="290" y="552" width="444" height="30" rx="15" fill="#ff2a2a" stroke="#070912" stroke-width="10"/>
    <rect x="304" y="560" width="112" height="11" rx="5" fill="#ffd0c4"/>
    <rect x="608" y="560" width="112" height="11" rx="5" fill="#ffd0c4"/>
    <rect x="450" y="601" width="124" height="42" rx="7" fill="#f2f1ea" stroke="#070912" stroke-width="8"/>
    <rect x="468" y="615" width="34" height="14" rx="3" fill="#1d2748"/>
    <rect x="514" y="615" width="42" height="14" rx="3" fill="#1d2748"/>
    <g fill="#c9ced8" stroke="#070912" stroke-width="8">
      <ellipse cx="362" cy="679" rx="30" ry="15"/><ellipse cx="662" cy="679" rx="30" ry="15"/>
    </g>
    </g>'''


def write(name, body, view="0 0 1024 1024", clip=""):
    if clip:
        body = f'<clipPath id="mask">{clip}</clipPath><g clip-path="url(#mask)">{body}</g>'
    svg = f'<svg xmlns="http://www.w3.org/2000/svg" width="{SIZE}" height="{SIZE}" viewBox="{view}">{body}</svg>'
    subprocess.run(["rsvg-convert", "-o", str(OUT / f"{name}.png")], input=svg.encode(), check=True)


# The square and round icons show the middle two thirds, as a launcher does with the layers.
CROP = "171 183 682 682"
write("icon_background", background())
write("icon_foreground", car())
write("icon_square", background() + car(), CROP, '<rect x="171" y="183" width="682" height="682" rx="130"/>')
write("icon_round", background() + car(), CROP, '<circle cx="512" cy="524" r="341"/>')
