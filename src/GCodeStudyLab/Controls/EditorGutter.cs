using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GCodeStudyLab.Models;

namespace GCodeStudyLab.Controls;

public sealed class EditorGutter : FrameworkElement
{
    public event Action<int>? LineClicked;

    private TextBox? _editor;
    private IReadOnlyList<ParsedLine> _parsedLines = Array.Empty<ParsedLine>();
    private int _activeLineIndex = -1;

    private static readonly Brush GutterBg = Freeze(new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC)));
    private static readonly Brush ActiveLineBg = Freeze(new SolidColorBrush(Color.FromArgb(0x1E, 0x0D, 0x94, 0x88)));
    private static readonly Brush LineNumBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)));
    private static readonly Brush ActiveNumBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x0F, 0x76, 0x6E)));
    private static readonly Pen DividerPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0))), 1.0));
    private static readonly Pen ActiveBarPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x0D, 0x94, 0x88))), 3.0));

    private static readonly Brush RapidDot = Freeze(new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06)));
    private static readonly Brush CutDot = Freeze(new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB)));
    private static readonly Brush SetupDot = Freeze(new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)));
    private static readonly Brush WarningDot = Freeze(new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26)));

    private static readonly Typeface MonoTypeface = new("Cascadia Mono, Consolas, Courier New");

    public EditorGutter()
    {
        Width = 50;
        ClipToBounds = true;
        Cursor = Cursors.Hand;
    }

    public void Attach(TextBox editor)
    {
        _editor = editor;
        _editor.TextChanged += (_, _) => InvalidateVisual();
        _editor.SizeChanged += (_, _) => InvalidateVisual();
        _editor.Loaded += (_, _) =>
        {
            var sv = FindScrollViewer(_editor);
            if (sv is not null)
                sv.ScrollChanged += (_, _) => InvalidateVisual();
            InvalidateVisual();
        };
    }

    public void UpdateState(IReadOnlyList<ParsedLine> parsedLines, int activeLineIndex)
    {
        _parsedLines = parsedLines;
        _activeLineIndex = activeLineIndex;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        dc.DrawRectangle(GutterBg, null, new Rect(0, 0, w, h));
        dc.DrawLine(DividerPen, new Point(w - 0.5, 0), new Point(w - 0.5, h));

        if (_editor is null || _editor.LineCount <= 0)
            return;

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double fontSize = _editor.FontSize;
        int lineCount = _editor.LineCount;

        for (int line = 0; line < lineCount; line++)
        {
            int charIdx = _editor.GetCharacterIndexFromLineIndex(line);
            if (charIdx < 0) continue;

            Rect rect = _editor.GetRectFromCharacterIndex(charIdx, trailingEdge: false);
            if (rect.IsEmpty) continue;

            // Translate rect relative to the gutter element (same vertical container)
            Point topPt = _editor.TranslatePoint(new Point(0, rect.Top), this);
            double lineTop = topPt.Y;
            double lineHeight = Math.Max(rect.Height, fontSize * 1.4);

            if (lineTop + lineHeight < 0 || lineTop > h)
                continue;

            bool isActive = line == _activeLineIndex;
            if (isActive)
            {
                dc.DrawRectangle(ActiveLineBg, null, new Rect(0, lineTop, w - 1, lineHeight));
                dc.DrawLine(ActiveBarPen, new Point(1.5, lineTop), new Point(1.5, lineTop + lineHeight));
            }

            // Status dot for line category
            if (line < _parsedLines.Count)
            {
                var cat = _parsedLines[line].Category;
                Brush? dotBrush = cat switch
                {
                    LineCategory.Rapid => RapidDot,
                    LineCategory.Cut => CutDot,
                    LineCategory.Setup or LineCategory.MachineControl => SetupDot,
                    LineCategory.Warning => WarningDot,
                    _ => null
                };
                if (_parsedLines[line].WarningMessage is not null)
                    dotBrush = WarningDot;

                if (dotBrush is not null)
                {
                    double dotY = lineTop + lineHeight * 0.5;
                    dc.DrawEllipse(dotBrush, null, new Point(11, dotY), 3.0, 3.0);
                }
            }

            // Right-aligned line number
            string numText = (line + 1).ToString(CultureInfo.InvariantCulture);
            var ft = new FormattedText(
                numText,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                MonoTypeface,
                Math.Max(10, fontSize - 1.5),
                isActive ? ActiveNumBrush : LineNumBrush,
                dpi);
            double textY = lineTop + (lineHeight - ft.Height) * 0.5;
            dc.DrawText(ft, new Point(w - ft.Width - 7, textY));
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_editor is null) return;

        Point clickPt = e.GetPosition(this);
        int lineCount = _editor.LineCount;
        for (int line = 0; line < lineCount; line++)
        {
            int charIdx = _editor.GetCharacterIndexFromLineIndex(line);
            if (charIdx < 0) continue;
            Rect rect = _editor.GetRectFromCharacterIndex(charIdx, trailingEdge: false);
            if (rect.IsEmpty) continue;
            Point topPt = _editor.TranslatePoint(new Point(0, rect.Top), this);
            if (clickPt.Y >= topPt.Y && clickPt.Y <= topPt.Y + Math.Max(rect.Height, 16))
            {
                LineClicked?.Invoke(line);
                break;
            }
        }
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer sv) return sv;
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var found = FindScrollViewer(VisualTreeHelper.GetChild(root, i));
            if (found is not null) return found;
        }
        return null;
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        if (freezable.CanFreeze) freezable.Freeze();
        return freezable;
    }
}
