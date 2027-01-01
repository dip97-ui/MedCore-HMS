# MedCore HMS walkthrough

`medcore-walkthrough.mp4` is a 56-second captioned walkthrough recorded against the live
deployment at <https://medcore-hms-b32h.onrender.com>. Every frame is a real screen from that
deployment, captured in the cloud browser at 1591x808, with no browser chrome.

| # | Frame | Caption |
| --- | --- | --- |
| - | Title | A multi-tenant hospital management platform: nine roles, many hospitals, one deployment |
| 1 | Sign in | One URL: the Angular client and the API in a single container |
| 2 | Hospital dashboard | Signed in as the Sunrise hospital admin: their hospital only |
| 3 | Patients | Register and search patients, with an MRN per hospital |
| 4 | Patient record | Allergies, visit history and the medical record |
| 5 | Appointments | Booked against real doctor slots; double-booking is refused |
| 6 | Billing | Invoices, payments and what is still owed |
| 7 | Pharmacy | Stock per batch, with low-stock and expiry flags |
| 8 | Super admin | No hospital on the account, so the platform view, not an error |
| 9 | Every hospital | Each hospital's own figures, with the platform total above |
| - | Closing | Repo and live URL |

Frames 2 and 8/9 are the role and tenant story in three shots: the hospital admin's tiles read
2 appointments and 3/6 beds for Sunrise, and the same tiles on the platform view read 6
appointments and 6/12 beds across Kaveri and Sunrise.

## Rebuilding it

`build.py` cuts the video from screenshots with ffmpeg: each frame is scaled to 1600x800, given a
slow zoom so it is never static, captioned in a band under the image (so the caption never covers
the UI) and concatenated. Output is 1600x900, 30fps, H.264.

```bash
python3 tools/walkthrough/build.py docs/walkthrough/medcore-walkthrough.mp4
```

The screenshot paths in `build.py` point at `/downloads/`, where the cloud browser saves captures;
replace them with your own captures to re-cut the video.

Two things about the demo data: revenue today reads zero because the seed issues no invoices for
the current day, and the free instance rebuilds its seeded database on each cold start.
