using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Controls.Shapes;
using ScreenToGif.Linux.Services;
using SkiaSharp;

namespace ScreenToGif.Linux.Controls;

public sealed class AnnotationDialog : Window
{
    public AnnotationDialog(AnnotationKind kind, string source, string? imagePath)
    {
        Background = Brush.Parse("#25272A");
        Title = kind switch
        {
            AnnotationKind.Keyboard => "Keystrokes",
            AnnotationKind.Cursor => "Mouse events",
            AnnotationKind.FreeDrawing => "Free drawing",
            AnnotationKind.TitleFrame => "Title frame",
            AnnotationKind.FreeText => "Free text",
            _ => kind.ToString()
        };
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;

        var bitmap = new Bitmap(source);
        Closed += (_, _) => bitmap.Dispose();
        var scale = Math.Min(620d / bitmap.PixelSize.Width, 340d / bitmap.PixelSize.Height);
        var width = scale * bitmap.PixelSize.Width;
        var height = scale * bitmap.PixelSize.Height;
        var preview = new Canvas
        {
            Width = width, Height = height, ClipToBounds = true,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = new ImageBrush(bitmap) { Stretch = Stretch.Fill }
        };
        var hasText = kind is AnnotationKind.Caption or AnnotationKind.TitleFrame or AnnotationKind.Keyboard or AnnotationKind.FreeText;
        var drag = kind is AnnotationKind.Shapes or AnnotationKind.Obfuscate or AnnotationKind.Cinemagraph or AnnotationKind.Watermark;
        var draw = kind == AnnotationKind.FreeDrawing;
        var point = kind is AnnotationKind.FreeText or AnnotationKind.Cursor;
        var hint = kind switch
        {
            AnnotationKind.FreeDrawing => "Draw on the image. Each drag makes a new stroke.",
            AnnotationKind.Cinemagraph => "Drag around the moving area. The rest freezes on this frame.",
            AnnotationKind.Obfuscate => "Drag over the area to cover in solid black.",
            AnnotationKind.Keyboard => "Enter the shortcut to show on the selected frames.",
            AnnotationKind.TitleFrame => "Insert a title before the first selected frame.",
            AnnotationKind.Cursor => "Click where the mouse event occurred.",
            AnnotationKind.FreeText => "Click where the text should start.",
            AnnotationKind.Progress => "Fill the bottom bar as the selection plays.",
            _ when drag => "Drag across the image to set the position and size.",
            _ => "Center a caption at the bottom of the selected frames."
        };
        var label = new TextBox { IsVisible = hasText, PlaceholderText = kind == AnnotationKind.Keyboard ? "Ctrl+C" : "Text", MaxLength = 300 };
        if (kind == AnnotationKind.Keyboard)
        {
            label.KeyDown += (_, e) =>
            {
                if (e.Key is Avalonia.Input.Key.Tab or Avalonia.Input.Key.Escape or Avalonia.Input.Key.Enter ||
                    e.KeyModifiers == Avalonia.Input.KeyModifiers.None) return;
                label.Text = new Avalonia.Input.KeyGesture(e.Key, e.KeyModifiers).ToString();
                e.Handled = true;
            };
        }
        var size = new NumericUpDown { Minimum = 1, Maximum = 512, Value = hasText ? 24 : point ? 15 : 4, FormatString = "0" };
        var delay = new NumericUpDown { Minimum = 1, Maximum = 600000, Value = 1000, FormatString = "0" };
        var colors = new ComboBox { ItemsSource = new[] { "White", "Black", "Red", "Blue", "Yellow", "Green" }, SelectedIndex = hasText ? 0 : 2 };
        var ellipse = new CheckBox { Content = "Ellipse", IsVisible = kind == AnnotationKind.Shapes };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        var apply = new Button { Content = "Apply", IsDefault = true };
        var reset = new Button { Content = "Clear", IsVisible = draw || drag || point };
        var strokes = new List<List<SKPoint>>();
        SKPoint? first = null;
        var box = new SKRect(0.1f, 0.1f, 0.1f, 0.1f);
        SKPoint At(Point p) => new((float)Math.Clamp(p.X / width, 0, 1), (float)Math.Clamp(p.Y / height, 0, 1));
        SKColor Ink()
        {
            var color = Color.Parse((string)colors.SelectedItem!);
            return new SKColor(color.R, color.G, color.B, color.A);
        }
        void Refresh()
        {
            apply.IsEnabled = (!drag || box.Width > 0 && box.Height > 0) &&
                (!hasText || !string.IsNullOrWhiteSpace(label.Text)) && (!draw || strokes.Count > 0) &&
                (!point || preview.Children.Count > 0);
        }
        void Move(SKPoint next)
        {
            if (first is not { } start) return;
            if (draw)
            {
                var last = strokes[^1][^1];
                strokes[^1].Add(next);
                preview.Children.Add(new Line
                {
                    StartPoint = new Point(last.X * width, last.Y * height),
                    EndPoint = new Point(next.X * width, next.Y * height),
                    Stroke = Brush.Parse((string)colors.SelectedItem!), StrokeThickness = (double)(size.Value ?? 4) * scale
                });
            }
            else
            {
                preview.Children.Clear();
                box = new SKRect(Math.Min(start.X, next.X), Math.Min(start.Y, next.Y),
                    Math.Max(start.X, next.X), Math.Max(start.Y, next.Y));
                Shape shape = point || ellipse.IsChecked == true ? new Ellipse() : new Rectangle();
                shape.Width = point ? 14 : box.Width * width;
                shape.Height = point ? 14 : box.Height * height;
                shape.Stroke = Brushes.DeepSkyBlue;
                shape.StrokeThickness = 2;
                Canvas.SetLeft(shape, box.Left * width - (point ? 7 : 0));
                Canvas.SetTop(shape, box.Top * height - (point ? 7 : 0));
                preview.Children.Add(shape);
            }
            Refresh();
        }
        preview.PointerPressed += (_, e) =>
        {
            if (!(draw || drag || point)) return;
            first = At(e.GetPosition(preview));
            if (draw) strokes.Add([first.Value]);
            e.Pointer.Capture(preview);
            Move(first.Value);
        };
        preview.PointerMoved += (_, e) => { if (!point) Move(At(e.GetPosition(preview))); };
        preview.PointerReleased += (_, e) => { first = null; e.Pointer.Capture(null); };
        preview.PointerCaptureLost += (_, _) => first = null;
        label.TextChanged += (_, _) => Refresh();
        reset.Click += (_, _) => { strokes.Clear(); box = default; preview.Children.Clear(); Refresh(); };
        cancel.Click += (_, _) => Close();
        apply.Click += (_, _) => Close(new FrameAnnotation(kind, box, Ink(), label.Text ?? "",
            (float)(size.Value ?? 4), ellipse.IsChecked == true, strokes, imagePath, (int)(delay.Value ?? 1000)));
        var options = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (hasText || point || draw || kind == AnnotationKind.Shapes)
        {
            options.Children.Add(new TextBlock { Text = "Size (px)", VerticalAlignment = VerticalAlignment.Center });
            options.Children.Add(size);
        }
        if (!drag || kind == AnnotationKind.Shapes) options.Children.Add(colors);
        options.Children.Add(ellipse);
        if (kind == AnnotationKind.TitleFrame)
        {
            options.Children.Add(new TextBlock { Text = "Delay (ms)", VerticalAlignment = VerticalAlignment.Center });
            options.Children.Add(delay);
        }
        Content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 10, MinWidth = 440,
            Children = { new TextBlock { Text = hint }, preview, label, options,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8, Children = { reset, cancel, apply } } }
        };
        Refresh();
    }
}
