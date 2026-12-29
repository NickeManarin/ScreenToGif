using SkiaSharp;

namespace ScreenToGif.Linux.Services;

public enum AnnotationKind
{
    Caption, FreeText, TitleFrame, Keyboard, FreeDrawing, Shapes, Progress, Cursor,
    Obfuscate, Watermark, Cinemagraph
}

public sealed record FrameAnnotation(AnnotationKind Kind, SKRect Region, SKColor Color,
    string Text = "", float Size = 24, bool Ellipse = false, List<List<SKPoint>>? Strokes = null,
    string? ImagePath = null, int DelayMs = 1000)
{
    public void Render(string source, string output, float progress)
    {
        using var frame = Decode(source);
        using var canvas = new SKCanvas(frame);
        using var paint = new SKPaint { IsAntialias = true, Color = Color, StrokeWidth = Size, StrokeCap = SKStrokeCap.Round };
        canvas.Scale(frame.Width, frame.Height);
        var box = Region;
        if (Kind == AnnotationKind.Progress)
        {
            canvas.DrawRect(0, 0.95f, progress, 0.05f, paint);
        }
        else if (Kind is AnnotationKind.Watermark or AnnotationKind.Cinemagraph)
        {
            using var image = Decode(ImagePath!);
            if (Kind == AnnotationKind.Cinemagraph)
            {
                canvas.ClipRect(box, SKClipOperation.Difference);
                box = new SKRect(0, 0, 1, 1);
                paint.BlendMode = SKBlendMode.Src;
            }
            paint.Color = SKColors.White;
            canvas.DrawBitmap(image, box, paint);
        }
        else if (Kind == AnnotationKind.Obfuscate)
        {
            paint.Color = SKColors.Black;
            paint.IsAntialias = false;
            canvas.DrawRect(box, paint);
        }
        else
        {
            canvas.ResetMatrix();
            var rect = new SKRect(box.Left * frame.Width, box.Top * frame.Height,
                box.Right * frame.Width, box.Bottom * frame.Height);
            switch (Kind)
            {
                case AnnotationKind.FreeDrawing:
                    foreach (var stroke in Strokes!)
                    {
                        using var path = new SKPath();
                        path.MoveTo(stroke[0].X * frame.Width, stroke[0].Y * frame.Height);
                        foreach (var point in stroke)
                            path.LineTo(point.X * frame.Width, point.Y * frame.Height);
                        paint.Style = SKPaintStyle.Stroke;
                        canvas.DrawPath(path, paint);
                    }
                    break;
                case AnnotationKind.Shapes:
                    paint.Style = SKPaintStyle.Stroke;
                    if (Ellipse) canvas.DrawOval(rect, paint);
                    else canvas.DrawRect(rect, paint);
                    break;
                case AnnotationKind.Cursor:
                    paint.Style = SKPaintStyle.Stroke;
                    paint.StrokeWidth = 3;
                    canvas.DrawCircle(rect.Left, rect.Top, Size, paint);
                    break;
                default:
                    if (Kind == AnnotationKind.TitleFrame)
                        canvas.Clear(SKColors.Black);
                    using (var font = new SKFont(SKTypeface.Default, Size))
                    {
                        font.Size = Math.Min(font.Size, frame.Height * 0.7f);
                        var width = font.MeasureText(Text);
                        if (width > frame.Width * 0.95f)
                            font.Size *= frame.Width * 0.95f / width;
                        var remaining = Math.Max(0, frame.Width - font.MeasureText(Text));
                        var x = Kind == AnnotationKind.FreeText ? Math.Min(rect.Left, remaining) : remaining / 2;
                        var y = Kind switch
                        {
                            AnnotationKind.TitleFrame => (frame.Height + font.Size * 0.7f) / 2,
                            AnnotationKind.FreeText => Math.Min(rect.Top + font.Size, frame.Height - font.Size * 0.25f),
                            _ => frame.Height - font.Size * 0.35f
                        };
                        if (Kind is AnnotationKind.Caption or AnnotationKind.Keyboard)
                        {
                            paint.Color = new SKColor(0, 0, 0, 190);
                            canvas.DrawRect(x - 4, y - font.Size, font.MeasureText(Text) + 8, font.Size * 1.3f, paint);
                            paint.Color = Color;
                        }
                        canvas.DrawText(Text, x, y, SKTextAlign.Left, font, paint);
                    }
                    break;
            }
        }
        using var stream = File.Create(output);
        if (!frame.Encode(stream, SKEncodedImageFormat.Png, 100))
            throw new IOException("Could not encode the edited frame.");
    }

    private static SKBitmap Decode(string path)
    {
        var size = EditorProjectBudget.ReadPngDimensions(path);
        if ((long)size.Width * size.Height > FrameTransformService.MaximumOutputPixels)
            throw new InvalidDataException("Resize the image before applying annotations.");
        return SKBitmap.Decode(path) ?? throw new InvalidDataException("Could not decode the PNG image.");
    }
}
