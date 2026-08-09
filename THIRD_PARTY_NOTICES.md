# Third-party notices

The x64 native tool bundle in `tools/x64/` is part of the development/runtime layout so the converter does not depend on WSL, Python, FFmpeg, or a system-installed HEIF encoder.

| Component | Used for | License / notice |
| --- | --- | --- |
| DirectXTex (`texconv.exe`) | JPEG XR decode and scRGB → BT.2020 PQ conversion | MIT; text in `tools/licenses/DirectXTex-MIT.txt` |
| libheif (`heif-enc.exe`, `heif-info.exe`) | HEIC container, NCLX and CLLI metadata | LGPL-3.0; text in `tools/licenses/libheif-COPYING.txt` |
| x265 Main10 | HEVC 10-bit encoding | GPL-2.0 or commercial license; text in `tools/licenses/x265-COPYING.txt` |

The supplied `heif-enc.exe` is linked with x265. Treat the bundled executable as GPL-affected for distribution purposes. Before public, closed-source, or commercial distribution, obtain legal advice and the appropriate encoder/patent licences. This project does not grant those rights.
