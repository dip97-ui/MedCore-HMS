#!/usr/bin/env python3
"""Cut the MedCore walkthrough from cloud-browser screenshots.

Every clip is a real screen from the live deployment, held for about five
seconds with a slow zoom so the frame is never static, and captioned in a band
under the image so the caption never covers the UI. Output is 1600x900 at 30fps,
H.264, which plays on a phone without re-encoding.
"""
import json
import os
import subprocess
import sys

FFMPEG = "/opt/instinct/media/bin/ffmpeg"
FONT = "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"
FONT_BOLD = "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"

W, H = 1600, 900
IMG_H = 800
BAND = H - IMG_H
FPS = 30
BG = "0x0d1b1e"
BAND_BG = "0x0d1b1e"
CAPTION_COLOR = "0xf2f7f7"
LABEL_COLOR = "0x5eead4"

FRAMES = [
    {"card": "title"},
    {"image": "/downloads/cloud-browser-20270101-054105.png", "seconds": 5.0,
     "label": "1. SIGN IN",
     "caption": "One URL: the Angular client and the API in a single container"},
    {"image": "/downloads/cloud-browser-20270101-054230.png", "seconds": 5.4,
     "label": "2. HOSPITAL DASHBOARD",
     "caption": "Signed in as the Sunrise hospital admin: their hospital only"},
    {"image": "/downloads/cloud-browser-20270101-053757.png", "seconds": 5.0,
     "label": "3. PATIENTS",
     "caption": "Register and search patients, with an MRN per hospital"},
    {"image": "/downloads/cloud-browser-20270101-053948.png", "seconds": 5.0,
     "label": "4. PATIENT RECORD",
     "caption": "Allergies, visit history and the medical record"},
    {"image": "/downloads/cloud-browser-20270101-053803.png", "seconds": 5.0,
     "label": "5. APPOINTMENTS",
     "caption": "Booked against real doctor slots; double-booking is refused"},
    {"image": "/downloads/cloud-browser-20270101-053808.png", "seconds": 5.0,
     "label": "6. BILLING",
     "caption": "Invoices, payments and what is still owed"},
    {"image": "/downloads/cloud-browser-20270101-053823.png", "seconds": 5.0,
     "label": "7. PHARMACY",
     "caption": "Stock per batch, with low-stock and expiry flags"},
    {"image": "/downloads/cloud-browser-20270101-054203.png", "seconds": 5.6,
     "label": "8. SUPER ADMIN",
     "caption": "No hospital on the account, so the platform view, not an error"},
    {"image": "/downloads/cloud-browser-20270101-054210.png", "seconds": 5.6,
     "label": "9. EVERY HOSPITAL",
     "caption": "Each hospital's own figures, with the platform total above"},
    {"card": "closing"},
]


def run(args):
    result = subprocess.run(args, capture_output=True, text=True)
    if result.returncode != 0:
        sys.stderr.write(result.stderr[-2000:])
        raise SystemExit(f"ffmpeg failed: {' '.join(args[:8])}...")


def caption_filters(label, caption, y_label, y_caption, size_label=26, size_caption=32):
    # drawtext does not wrap: split the caption into lines that fit the width.
    import textwrap
    lines = textwrap.wrap(caption, width=62) or [""]
    filters = []
    if label:
        filters.append(
            f"drawtext=fontfile={FONT_BOLD}:text='{escape(label)}':"
            f"fontcolor={LABEL_COLOR}:fontsize={size_label}:x=48:y={y_label}")
    for i, line in enumerate(lines[:2]):
        filters.append(
            f"drawtext=fontfile={FONT}:text='{escape(line)}':"
            f"fontcolor={CAPTION_COLOR}:fontsize={size_caption}:x=48:y={y_caption + i * (size_caption + 8)}")
    return filters


def escape(text):
    return text.replace("\\", "\\\\").replace(":", "\\:").replace("'", "\u2019").replace("%", "\\%")


def image_clip(frame, out_path):
    seconds = frame.get("seconds", 5.0)
    frames = int(seconds * FPS)
    # Scale the page to the frame width, then zoom from 1.00 to 1.06 over the
    # clip so the frame keeps moving without cutting any of the UI off.
    zoom = (
        f"scale={W}:{IMG_H}:force_original_aspect_ratio=increase,"
        f"crop={W}:{IMG_H},"
        f"zoompan=z='min(1+0.00045*on,1.045)':x='iw/2-(iw/zoom/2)':y='ih/2-(ih/zoom/2)':"
        f"d=1:s={W}x{IMG_H}:fps={FPS}"
    )
    filters = [zoom,
               f"pad={W}:{H}:0:0:color={BG}",
               f"drawbox=x=0:y={IMG_H}:w={W}:h={BAND}:color={BAND_BG}@1:t=fill"]
    filters += caption_filters(frame.get("label", ""), frame.get("caption", ""),
                               y_label=IMG_H + 12, y_caption=IMG_H + 48)
    filters.append("format=yuv420p")
    run([FFMPEG, "-y", "-loop", "1", "-framerate", str(FPS), "-t", f"{seconds}", "-i", frame["image"],
         "-filter_complex", ",".join(filters), "-frames:v", str(frames),
         "-r", str(FPS), "-c:v", "libx264", "-preset", "medium", "-crf", "20",
         "-pix_fmt", "yuv420p", out_path])


def title_clip(frame, out_path):
    seconds = frame.get("seconds", 4.6)
    filters = [
        f"drawtext=fontfile={FONT_BOLD}:text='MedCore HMS':fontcolor=0xffffff:fontsize=92:x=(w-text_w)/2:y=250",
        f"drawtext=fontfile={FONT}:text='A multi-tenant hospital management platform':fontcolor=0xb7c9c9:fontsize=40:x=(w-text_w)/2:y=380",
        f"drawtext=fontfile={FONT}:text='nine roles, many hospitals, one deployment':fontcolor=0xb7c9c9:fontsize=36:x=(w-text_w)/2:y=440",
        f"drawtext=fontfile={FONT_BOLD}:text='Recorded against the live demo':fontcolor={LABEL_COLOR}:fontsize=32:x=(w-text_w)/2:y=560",
        f"drawtext=fontfile={FONT}:text='ASP.NET Core 10  ·  EF Core  ·  SQL Server  ·  Angular 21':fontcolor=0x8fa8a8:fontsize=28:x=(w-text_w)/2:y=620",
        "format=yuv420p",
    ]
    run([FFMPEG, "-y", "-f", "lavfi", "-i", f"color=c={BG}:s={W}x{H}:r={FPS}:d={seconds}",
         "-vf", ",".join(filters), "-c:v", "libx264", "-preset", "medium", "-crf", "20",
         "-pix_fmt", "yuv420p", out_path])


def closing_clip(frame, out_path):
    seconds = frame.get("seconds", 5.0)
    filters = [
        f"drawtext=fontfile={FONT_BOLD}:text='MedCore HMS':fontcolor=0xffffff:fontsize=64:x=(w-text_w)/2:y=300",
        f"drawtext=fontfile={FONT}:text='github.com/dip97-ui/MedCore-HMS':fontcolor={LABEL_COLOR}:fontsize=36:x=(w-text_w)/2:y=410",
        f"drawtext=fontfile={FONT}:text='medcore-hms-b32h.onrender.com':fontcolor={LABEL_COLOR}:fontsize=36:x=(w-text_w)/2:y=470",
        f"drawtext=fontfile={FONT}:text='Demo dataset seeded on boot; free instance sleeps when idle':fontcolor=0x8fa8a8:fontsize=26:x=(w-text_w)/2:y=560",
        "format=yuv420p",
    ]
    run([FFMPEG, "-y", "-f", "lavfi", "-i", f"color=c={BG}:s={W}x{H}:r={FPS}:d={seconds}",
         "-vf", ",".join(filters), "-c:v", "libx264", "-preset", "medium", "-crf", "20",
         "-pix_fmt", "yuv420p", out_path])


def main():
    out = sys.argv[1]
    workdir = os.path.dirname(os.path.abspath(out))
    clips_dir = os.path.join(workdir, "clips")
    os.makedirs(clips_dir, exist_ok=True)

    clips = []
    for index, frame in enumerate(FRAMES):
        clip = os.path.join(clips_dir, f"{index:02d}.mp4")
        kind = frame.get("card")
        if kind == "title":
            title_clip(frame, clip)
        elif kind == "closing":
            closing_clip(frame, clip)
        else:
            if not os.path.exists(frame["image"]):
                raise SystemExit(f"missing screenshot: {frame['image']}")
            image_clip(frame, clip)
        clips.append(clip)
        print(f"clip {index}: {frame.get('label', kind)}")

    listing = os.path.join(workdir, "clips.txt")
    with open(listing, "w") as handle:
        for clip in clips:
            handle.write(f"file '{clip}'\n")

    run([FFMPEG, "-y", "-f", "concat", "-safe", "0", "-i", listing,
         "-c", "copy", "-movflags", "+faststart", out])
    total = subprocess.run(["/opt/instinct/media/bin/ffprobe", "-v", "error",
                            "-show_entries", "format=duration", "-of",
                            "default=nw=1:nk=1", out], capture_output=True, text=True).stdout.strip()
    print(f"wrote {out} ({float(total):.1f}s, {len(clips)} clips)")


if __name__ == "__main__":
    main()
