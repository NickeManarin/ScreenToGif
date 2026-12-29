# Image

The Image tab can resize, crop, horizontally or vertically flip, and rotate
selected frames in either direction. These operations are staged through FFmpeg
and participate in the editor's undo/redo history without changing frame timing
or order. Bounded Border and drop-shadow effects use the same safe path.

## Annotate a selection

Select one or more frames and use the Image ribbon. Caption centers text at the bottom. Free text starts at a point you click. Title frame inserts a black title card before the first selected frame, with its own delay. For Keystrokes enter a shortcut label. For Mouse events click the location to mark. Both marks are manual so imported videos work without recorded input data.

Draw directly on the first selected image, or drag a box to place a rectangle, ellipse or PNG watermark. Obfuscate covers the box in opaque black. Check the exported image before sharing, especially if the sensitive content moves. For Cinemagraph select at least two equally sized frames and drag around the area that should keep moving. Everything outside it freezes on the first selected frame. Progress fills the bottom bar by frame count.

Apply writes the edit to the selected frames in timeline order. Undo reverses the whole edit. Annotations are rasterized and use relative positions. Resize frames above 16,777,216 pixels before annotating.

Options → Tasks applies an optional border, shadow and progress bar in that order when a new recording opens. Undo reverses one task at a time. Loading a saved project or inserting a recording does not rerun tasks.
