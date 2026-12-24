# QR scan tests

Run on 24 December 2026, before the first release. Six short links, each in three conditions: clean, small and blurred,
and tilted with noise. Eighteen images per style, read by three scanner engines.

| Pattern | Corners | ZXing | jsQR | OpenCV |
|---|---|---:|---:|---:|
| Square | Square | 18 | 12 | 16 |
| Square | Rounded | 18 | 12 | 1 |
| Square | Circle | 18 | 18 | 0 |
| Rounded | Square | 18 | 12 | 16 |
| Rounded | Rounded | 18 | 12 | 0 |
| Rounded | Circle | 18 | 18 | 0 |
| Dots at 90% size (rejected) | Square | 18 | 1 | 17 |
| Dots at 98% size (used) | Square | 18 | 12 | 17 |
| Dots at 98% size (used) | Circle | 18 | 18 | 0 |

What follows from it:

- Dots are 98% of a module with a 0.41 radius. Smaller dots failed with jsQR.
- OpenCV's basic detector needs square corners, so the design screen says that square corners work most widely.
- A code with a logo and a frame was read by ZXing and jsQR.

These are software engines and synthetic images. **Still to do before launch:** test printed samples at 2 cm and larger with
the camera apps of common Android phones and iPhones, and with the major UPI apps.
