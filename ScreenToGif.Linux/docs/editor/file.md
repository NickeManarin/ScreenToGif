# File

File can create a dimension/count/delay-defined blank project, reopen saved Linux
projects from a pruned most-recent list, and discard the active workspace with
unsaved-work confirmation. Project saves replace the destination only after a
complete temporary archive is ready.

Animated-image and video imports preserve per-frame durations when the source
exposes them, with stream timing used only as a fallback. Imports preflight
declared workloads before materializing timeline PNGs, then recheck actual
generated frames and dimensions before they reach the timeline. Projects are
limited to 10,000 frames and imports to one billion decoded pixels. Project loads
apply the same decoded-image bounds, and every timeline mutation stays within the
archive's per-frame and total storage limits.

Mixed-size exports center frames on the largest black canvas. MP4 and WebM
canvases are rounded up to even dimensions for their encoders. GIF export
requires frame delays of at least 10 ms.

## Insert a recording

Choose Recording, Webcam or Board in File → Insert. Stop the recording and choose the beginning, the end, or the position before or after the selected frame. Undo removes the inserted frames together. File → New replaces the project after the usual unsaved-work check.

## Project exchange

Use Load or drop a single `.stg` or `.stg-linux` file. In Save as, choose the Windows project type and use a filename ending in `.stg` for exchange. The extension determines the format. The files carry PNG images, frame order and delays. Editing history, input event data and editable layers do not travel with them. The Windows reader expects a ZIP with `Project.json` and PNGs at its root. Legacy layouts are unsupported.

## Export and upload

File → More offers animated WebP, AVI, MKV, MOV and a ZIP of numbered PNG frames. Video export needs the corresponding FFmpeg muxer and encoder. File → Presets saves a format and quality under a name. Pick that name to reuse it or choose Delete preset to remove it.

File → Gifski uses the optional `libgifski.so` shared library with PNG support on the library search path. The command-line program alone is insufficient. Use frame delays of 20 to 655350 ms. Gifski can combine identical frames. The standard GIF button uses FFmpeg.

File → Upload sends a selected file to a signed HTTPS PUT URL from your storage provider. Check the host and filename before confirming. The link must permit a PUT with no extra headers or redirects. The app keeps no credentials or upload history. If you stop a transfer, check the destination before retrying.
