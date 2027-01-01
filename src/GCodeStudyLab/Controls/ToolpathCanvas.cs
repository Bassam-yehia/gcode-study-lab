using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GCodeStudyLab.Models;

namespace GCodeStudyLab.Controls;

public sealed class ToolpathCanvas : FrameworkElement
{
    public event Action<int>? SegmentClicked;

    private ParseResult? _result;
    private int _activeLineIndex = -1;
    private double _animationProgress = 1.0;
    private bool _showFutureDimmed;

    // Camera transform: screenX = _panX + worldX * _scale, screenY = _panY - worldY * _scale
    private double _scale = 6.0;
    private double _panX = 80.0;
    private double _panY = 360.0;
    private bool _hasFittedOnce;

    // Drag / click state
    private bool _isDragging;
    private bool _dragMoved;
    private Point _dragStartMouse;
    private double _dragStartPanX;
    private double _dragStartPanY;

    // Frozen brushes & pens (clean drafting-table light palette)
    private static readonly Brush BgBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)));
    private static readonly Brush TextMutedBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)));
    private static readonly Brush TextPrimaryBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A)));
    private static readonly Brush LegendBgBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xEC, 0xFF, 0xFF, 0xFF)));
    private static readonly Brush ToolHaloBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x36, 0x0D, 0x94, 0x88)));
    private static readonly Brush ToolCoreBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x0D, 0x94, 0x88)));
    private static readonly Brush WhiteBrush = Freeze(Brushes.White);
    private static readonly Brush RapidColorBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06)));
    private static readonly Brush CutColorBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB)));
    private static readonly Brush DrillFillBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x26, 0x25, 0x63, 0xEB)));
    private static readonly Brush ActiveDrillFillBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x38, 0x0D, 0x94, 0x88)));

    private static readonly Pen MinorGridPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9))), 1.0));
    private static readonly Pen MajorGridPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0))), 1.0));
    private static readonly Pen AxisPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8))), 1.4));
    private static readonly Pen BorderPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1))), 1.0));

    private static readonly Pen RapidPen = Freeze(CreateDashedPen(Color.FromRgb(0xD9, 0x77, 0x06), 1.8));
    private static readonly Pen RapidDimPen = Freeze(CreateDashedPen(Color.FromArgb(0x40, 0xD9, 0x77, 0x06), 1.5));
    private static readonly Pen CutPen = Freeze(CreateRoundPen(Color.FromRgb(0x25, 0x63, 0xEB), 2.5));
    private static readonly Pen CutDimPen = Freeze(CreateRoundPen(Color.FromArgb(0x3D, 0x25, 0x63, 0xEB), 2.0));
    private static readonly Pen ActivePen = Freeze(CreateRoundPen(Color.FromRgb(0x0D, 0x94, 0x88), 3.6));
    private static readonly Pen ActiveRapidPen = Freeze(CreateDashedPen(Color.FromRgb(0x0D, 0x94, 0x88), 3.0));
    private static readonly Pen ToolOutlinePen = Freeze(new Pen(ToolCoreBrush, 2.2));
    private static readonly Pen PillBorderPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1))), 1.0));

    private static readonly Typeface UiTypeface = new("Segoe UI");
    private static readonly Typeface MonoTypeface = new("Cascadia Mono, Consolas, Courier New");

    public ToolpathCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        Cursor = Cursors.Cross;
        SizeChanged += (_, _) =>
        {
            if (!_hasFittedOnce && ActualWidth > 10 && ActualHeight > 10)
            {
                FitToBounds();
            }
            InvalidateVisual();
        };
    }

    public void SetData(ParseResult result, int activeLineIndex, double animationProgress, bool showFutureDimmed)
    {
        _result = result;
        _activeLineIndex = activeLineIndex;
        _animationProgress = Math.Clamp(animationProgress, 0.0, 1.0);
        _showFutureDimmed = showFutureDimmed;
        InvalidateVisual();
    }

    public void FitToBounds()
    {
        if (ActualWidth < 20 || ActualHeight < 20)
            return;

        double minX = -5, maxX = 70, minY = -5, maxY = 55;
        if (_result is { HasGeometry: true } r)
        {
            minX = Math.Min(0, r.MinX);
            maxX = Math.Max(10, r.MaxX);
            minY = Math.Min(0, r.MinY);
            maxY = Math.Max(10, r.MaxY);
        }

        double worldW = Math.Max(10, maxX - minX);
        double worldH = Math.Max(10, maxY - minY);

        double padLeft = 58;
        double padRight = 46;
        double padTop = 50;
        double padBottom = 46;

        double availW = Math.Max(40, ActualWidth - padLeft - padRight);
        double availH = Math.Max(40, ActualHeight - padTop - padBottom);

        _scale = Math.Clamp(Math.Min(availW / worldW, availH / worldH), 0.25, 120.0);

        double midX = (minX + maxX) * 0.5;
        double midY = (minY + maxY) * 0.5;
        double centerScreenX = padLeft + availW * 0.5;
        double centerScreenY = padTop + availH * 0.5;

        _panX = centerScreenX - midX * _scale;
        _panY = centerScreenY + midY * _scale;
        _hasFittedOnce = true;

        InvalidateVisual();
    }

    private Point WorldToScreen(Point2D p) => new(_panX + p.X * _scale, _panY - p.Y * _scale);
    private Point2D ScreenToWorld(Point s) => new((s.X - _panX) / _scale, (_panY - s.Y) / _scale);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        dc.DrawRectangle(BgBrush, null, new Rect(0, 0, w, h));

        DrawGridAndAxes(dc, w, h);

        bool hasGeometry = _result is { HasGeometry: true };
        if (hasGeometry)
        {
            DrawSegments(dc, _result!);
        }
        else
        {
            DrawEmptyPrompt(dc, w, h);
        }

        DrawLegend(dc, w);
    }

    private void DrawGridAndAxes(DrawingContext dc, double w, double h)
    {
        double majorStep = ChooseGridStep(_scale);
        double minorStep = majorStep / 2.0;

        var topLeft = ScreenToWorld(new Point(0, 0));
        var bottomRight = ScreenToWorld(new Point(w, h));

        double minX = topLeft.X;
        double maxX = bottomRight.X;
        double minY = bottomRight.Y;
        double maxY = topLeft.Y;

        // Minor grid
        double startMinorX = Math.Floor(minX / minorStep) * minorStep;
        for (double x = startMinorX; x <= maxX; x += minorStep)
        {
            double sx = Math.Round(_panX + x * _scale) + 0.5;
            dc.DrawLine(MinorGridPen, new Point(sx, 0), new Point(sx, h));
        }

        double startMinorY = Math.Floor(minY / minorStep) * minorStep;
        for (double y = startMinorY; y <= maxY; y += minorStep)
        {
            double sy = Math.Round(_panY - y * _scale) + 0.5;
            dc.DrawLine(MinorGridPen, new Point(0, sy), new Point(w, sy));
        }

        // Major grid
        double startMajorX = Math.Floor(minX / majorStep) * majorStep;
        for (double x = startMajorX; x <= maxX; x += majorStep)
        {
            double sx = Math.Round(_panX + x * _scale) + 0.5;
            dc.DrawLine(MajorGridPen, new Point(sx, 0), new Point(sx, h));
        }

        double startMajorY = Math.Floor(minY / majorStep) * majorStep;
        for (double y = startMajorY; y <= maxY; y += majorStep)
        {
            double sy = Math.Round(_panY - y * _scale) + 0.5;
            dc.DrawLine(MajorGridPen, new Point(0, sy), new Point(w, sy));
        }

        // Zero axes
        if (_panX >= 0 && _panX <= w)
        {
            double sx = Math.Round(_panX) + 0.5;
            dc.DrawLine(AxisPen, new Point(sx, 0), new Point(sx, h));
        }
        if (_panY >= 0 && _panY <= h)
        {
            double sy = Math.Round(_panY) + 0.5;
            dc.DrawLine(AxisPen, new Point(0, sy), new Point(w, sy));
        }

        // Origin (0,0) subtle marker
        var origin = WorldToScreen(new Point2D(0, 0));
        if (origin.X >= -20 && origin.X <= w + 20 && origin.Y >= -20 && origin.Y <= h + 20)
        {
            dc.DrawEllipse(null, AxisPen, origin, 4.5, 4.5);
            var origText = MakeText("(0,0)", 10, TextMutedBrush, MonoTypeface);
            dc.DrawText(origText, new Point(origin.X + 7, origin.Y + 4));
        }

        // Edge numeric tick labels
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        for (double x = startMajorX; x <= maxX; x += majorStep)
        {
            double sx = _panX + x * _scale;
            if (sx < 34 || sx > w - 44) continue;
            string label = FormatTick(x);
            var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                MonoTypeface, 10, TextMutedBrush, dpi);
            dc.DrawText(ft, new Point(sx - ft.Width * 0.5, h - 18));
        }

        for (double y = startMajorY; y <= maxY; y += majorStep)
        {
            double sy = _panY - y * _scale;
            if (sy < 14 || sy > h - 26) continue;
            string label = FormatTick(y);
            var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                MonoTypeface, 10, TextMutedBrush, dpi);
            dc.DrawText(ft, new Point(8, sy - ft.Height * 0.5));
        }

        // Axis direction tags
        var xLabel = MakeText("+X", 10, TextPrimaryBrush, MonoTypeface);
        dc.DrawText(xLabel, new Point(w - 22, h - 18));
        var yLabel = MakeText("+Y", 10, TextPrimaryBrush, MonoTypeface);
        dc.DrawText(yLabel, new Point(8, 8));
    }

    private void DrawSegments(DrawingContext dc, ParseResult result)
    {
        ToolpathSegment? activeSeg = null;
        ToolpathSegment? lastCompletedSeg = null;
        int lastGeoLine = result.Segments[^1].LineIndex;
        bool dimFuture = _showFutureDimmed && _activeLineIndex >= 0 && _activeLineIndex < lastGeoLine;

        // Pass 1: Non-active segments
        foreach (var seg in result.Segments)
        {
            if (seg.LineIndex == _activeLineIndex)
            {
                activeSeg = seg;
                continue;
            }

            bool isFuture = dimFuture && seg.LineIndex > _activeLineIndex;
            if (!isFuture && seg.LineIndex < _activeLineIndex)
                lastCompletedSeg = seg;

            if (seg.Kind == SegmentKind.Drill)
            {
                DrawDrillMarker(dc, seg, isFuture ? CutDimPen : CutPen, isFuture ? null : DrillFillBrush, isActive: false);
            }
            else
            {
                Pen pen = seg.Kind == SegmentKind.Rapid
                    ? (isFuture ? RapidDimPen : RapidPen)
                    : (isFuture ? CutDimPen : CutPen);
                DrawPolyline(dc, seg.Points, pen);
            }
        }

        // Pass 2: Active segment highlighted in teal + animated partial draw
        if (activeSeg is not null)
        {
            if (activeSeg.Kind == SegmentKind.Drill)
            {
                DrawDrillMarker(dc, activeSeg, ActivePen, ActiveDrillFillBrush, isActive: true);
                var pt = activeSeg.Points[0];
                DrawToolhead(dc, pt, activeSeg.EndZ, result.FinalState.UnitLabel);
            }
            else
            {
                // Draw faint full preview of the active line when animating mid-way
                if (_animationProgress < 0.999)
                {
                    Pen ghostPen = activeSeg.Kind == SegmentKind.Rapid ? RapidDimPen : CutDimPen;
                    DrawPolyline(dc, activeSeg.Points, ghostPen);
                }

                var partial = SlicePolyline(activeSeg.Points, _animationProgress);
                Pen activePen = activeSeg.Kind == SegmentKind.Rapid ? ActiveRapidPen : ActivePen;
                DrawPolyline(dc, partial, activePen);

                // Start & end dots for active segment
                var startPt = WorldToScreen(activeSeg.Points[0]);
                dc.DrawEllipse(WhiteBrush, activePen, startPt, 4.0, 4.0);

                if (partial.Count >= 2)
                {
                    var tip = partial[^1];
                    var prev = partial[^2];
                    DrawDirectionArrow(dc, WorldToScreen(prev), WorldToScreen(tip));
                }

                var headWorld = partial[^1];
                double curZ = activeSeg.StartZ + (activeSeg.EndZ - activeSeg.StartZ) * _animationProgress;
                DrawToolhead(dc, headWorld, curZ, result.FinalState.UnitLabel);
            }
        }
        else if (lastCompletedSeg is not null && lastCompletedSeg.Points.Count > 0)
        {
            var pt = lastCompletedSeg.Points[^1];
            DrawToolhead(dc, pt, lastCompletedSeg.EndZ, result.FinalState.UnitLabel);
        }
        else if (_activeLineIndex >= 0 && _activeLineIndex < result.Lines.Count)
        {
            var st = result.Lines[_activeLineIndex].StateAfter;
            DrawToolhead(dc, new Point2D(st.X, st.Y), st.Z, st.UnitLabel);
        }
    }

    private void DrawPolyline(DrawingContext dc, IReadOnlyList<Point2D> points, Pen pen)
    {
        if (points.Count < 2) return;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(WorldToScreen(points[0]), isFilled: false, isClosed: false);
            for (int i = 1; i < points.Count; i++)
                ctx.LineTo(WorldToScreen(points[i]), isStroked: true, isSmoothJoin: true);
        }
        geo.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }

    private void DrawDrillMarker(DrawingContext dc, ToolpathSegment seg, Pen pen, Brush? fill, bool isActive)
    {
        var c = WorldToScreen(seg.Points[0]);
        double r = isActive ? 10.5 : 8.0;
        dc.DrawEllipse(fill, pen, c, r, r);
        dc.DrawLine(pen, new Point(c.X - r - 3, c.Y), new Point(c.X + r + 3, c.Y));
        dc.DrawLine(pen, new Point(c.X, c.Y - r - 3), new Point(c.X, c.Y + r + 3));
    }

    private static void DrawDirectionArrow(DrawingContext dc, Point from, Point to)
    {
        double dx = to.X - from.X;
        double dy = to.Y - from.Y;
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 12) return;

        double ux = dx / len;
        double uy = dy / len;
        var tip = new Point(to.X - ux * 10, to.Y - uy * 10);
        double size = 6.5;
        var left = new Point(tip.X - ux * size - uy * (size * 0.55), tip.Y - uy * size + ux * (size * 0.55));
        var right = new Point(tip.X - ux * size + uy * (size * 0.55), tip.Y - uy * size - ux * (size * 0.55));

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(tip, isFilled: true, isClosed: true);
            ctx.LineTo(left, true, false);
            ctx.LineTo(right, true, false);
        }
        geo.Freeze();
        dc.DrawGeometry(ToolCoreBrush, null, geo);
    }

    private void DrawToolhead(DrawingContext dc, Point2D worldPt, double z, string unit)
    {
        var s = WorldToScreen(worldPt);
        dc.DrawEllipse(ToolHaloBrush, null, s, 14, 14);
        dc.DrawEllipse(WhiteBrush, ToolOutlinePen, s, 7.5, 7.5);
        dc.DrawEllipse(ToolCoreBrush, null, s, 3.0, 3.0);

        string label = $"({worldPt.X:0.##}, {worldPt.Y:0.##}) Z{z:0.##} {unit}";
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            MonoTypeface, 10.5, TextPrimaryBrush, dpi);

        double padX = 6, padY = 3;
        double boxW = ft.Width + padX * 2;
        double boxH = ft.Height + padY * 2;
        double bx = s.X + 14;
        double by = s.Y - boxH - 8;

        if (bx + boxW > ActualWidth - 8) bx = s.X - boxW - 14;
        if (by < 8) by = s.Y + 14;

        dc.DrawRoundedRectangle(LegendBgBrush, PillBorderPen, new Rect(bx, by, boxW, boxH), 4, 4);
        dc.DrawText(ft, new Point(bx + padX, by + padY));
    }

    private void DrawLegend(DrawingContext dc, double w)
    {
        double boxW = 248;
        double boxH = 26;
        double x = Math.Max(8, w - boxW - 12);
        double y = 10;

        dc.DrawRoundedRectangle(LegendBgBrush, BorderPen, new Rect(x, y, boxW, boxH), 4, 4);

        double cy = y + boxH * 0.5;
        var rapidText = MakeText("Rapid", 10.5, TextPrimaryBrush, UiTypeface);
        var cutText = MakeText("Cut", 10.5, TextPrimaryBrush, UiTypeface);
        var activeText = MakeText("Active", 10.5, TextPrimaryBrush, UiTypeface);
        var toolText = MakeText("Tool", 10.5, TextPrimaryBrush, UiTypeface);

        // Rapid sample
        dc.DrawLine(RapidPen, new Point(x + 10, cy), new Point(x + 28, cy));
        dc.DrawText(rapidText, new Point(x + 33, cy - rapidText.Height * 0.5));

        // Cut sample
        dc.DrawLine(CutPen, new Point(x + 74, cy), new Point(x + 92, cy));
        dc.DrawText(cutText, new Point(x + 97, cy - cutText.Height * 0.5));

        // Active / Tool sample
        dc.DrawLine(ActivePen, new Point(x + 128, cy), new Point(x + 146, cy));
        dc.DrawText(activeText, new Point(x + 151, cy - activeText.Height * 0.5));

        // Tool dot
        dc.DrawEllipse(WhiteBrush, ToolOutlinePen, new Point(x + 198, cy), 4.5, 4.5);
        dc.DrawEllipse(ToolCoreBrush, null, new Point(x + 198, cy), 1.8, 1.8);
        dc.DrawText(toolText, new Point(x + 207, cy - toolText.Height * 0.5));
    }

    private void DrawEmptyPrompt(DrawingContext dc, double w, double h)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var title = new FormattedText(
            "Type G-code on the left or pick a lesson above",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            UiTypeface,
            14,
            TextPrimaryBrush,
            dpi);
        var sub = new FormattedText(
            "Try:  G01 X40 Y20 F300",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            MonoTypeface,
            12,
            TextMutedBrush,
            dpi);

        dc.DrawText(title, new Point((w - title.Width) * 0.5, h * 0.5 - 18));
        dc.DrawText(sub, new Point((w - sub.Width) * 0.5, h * 0.5 + 8));
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        Point mouse = e.GetPosition(this);
        var worldBefore = ScreenToWorld(mouse);

        double factor = e.Delta > 0 ? 1.18 : 1.0 / 1.18;
        _scale = Math.Clamp(_scale * factor, 0.25, 200.0);

        _panX = mouse.X - worldBefore.X * _scale;
        _panY = mouse.Y + worldBefore.Y * _scale;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        _isDragging = true;
        _dragMoved = false;
        _dragStartMouse = e.GetPosition(this);
        _dragStartPanX = _panX;
        _dragStartPanY = _panY;
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_isDragging) return;

        Point current = e.GetPosition(this);
        Vector delta = current - _dragStartMouse;
        if (delta.Length > 4)
            _dragMoved = true;

        _panX = _dragStartPanX + delta.X;
        _panY = _dragStartPanY + delta.Y;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_isDragging) return;

        bool wasClick = !_dragMoved;
        _isDragging = false;
        ReleaseMouseCapture();

        if (wasClick && _result is { HasGeometry: true })
        {
            Point clickPt = e.GetPosition(this);
            int hitLine = HitTestSegment(clickPt, _result.Segments, tolerancePx: 10.0);
            if (hitLine >= 0)
                SegmentClicked?.Invoke(hitLine);
        }
    }

    private int HitTestSegment(Point screenPt, IReadOnlyList<ToolpathSegment> segments, double tolerancePx)
    {
        double bestDist = tolerancePx;
        int bestLine = -1;

        foreach (var seg in segments)
        {
            if (seg.Kind == SegmentKind.Drill)
            {
                var c = WorldToScreen(seg.Points[0]);
                double d = (c - screenPt).Length;
                if (d < Math.Max(tolerancePx, 12.0) && d < bestDist + 2)
                {
                    bestDist = d;
                    bestLine = seg.LineIndex;
                }
                continue;
            }

            for (int i = 0; i < seg.Points.Count - 1; i++)
            {
                var a = WorldToScreen(seg.Points[i]);
                var b = WorldToScreen(seg.Points[i + 1]);
                double d = PointToSegmentDistance(screenPt, a, b);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestLine = seg.LineIndex;
                }
            }
        }

        return bestLine;
    }

    private static List<Point2D> SlicePolyline(IReadOnlyList<Point2D> pts, double progress)
    {
        if (pts.Count <= 1 || progress >= 0.999)
            return pts.ToList();

        double total = 0;
        for (int i = 0; i < pts.Count - 1; i++)
            total += Dist(pts[i], pts[i + 1]);

        if (total < 1e-6)
            return [pts[0]];

        double target = total * progress;
        double walked = 0;
        var result = new List<Point2D> { pts[0] };

        for (int i = 0; i < pts.Count - 1; i++)
        {
            double segLen = Dist(pts[i], pts[i + 1]);
            if (walked + segLen >= target)
            {
                double t = segLen > 1e-9 ? (target - walked) / segLen : 0;
                result.Add(new Point2D(
                    pts[i].X + (pts[i + 1].X - pts[i].X) * t,
                    pts[i].Y + (pts[i + 1].Y - pts[i].Y) * t));
                break;
            }

            result.Add(pts[i + 1]);
            walked += segLen;
        }

        return result;
    }

    private static double Dist(Point2D a, Point2D b)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static double PointToSegmentDistance(Point p, Point a, Point b)
    {
        double vx = b.X - a.X;
        double vy = b.Y - a.Y;
        double wx = p.X - a.X;
        double wy = p.Y - a.Y;
        double c1 = vx * wx + vy * wy;
        if (c1 <= 0) return (p - a).Length;
        double c2 = vx * vx + vy * vy;
        if (c2 <= c1) return (p - b).Length;
        double t = c1 / c2;
        var proj = new Point(a.X + t * vx, a.Y + t * vy);
        return (p - proj).Length;
    }

    private static double ChooseGridStep(double scale)
    {
        double targetPx = 64.0;
        double[] steps = [0.5, 1, 2, 5, 10, 20, 25, 50, 100, 200, 500];
        foreach (double s in steps)
        {
            if (s * scale >= targetPx * 0.72)
                return s;
        }
        return 1000;
    }

    private static string FormatTick(double value)
    {
        if (Math.Abs(value) < 1e-6) return "0";
        return value.ToString("0.#", CultureInfo.InvariantCulture);
    }

    private FormattedText MakeText(string text, double size, Brush brush, Typeface typeface)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, brush, dpi);
    }

    private static Pen CreateRoundPen(Color color, double thickness)
    {
        var pen = new Pen(Freeze(new SolidColorBrush(color)), thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        return pen;
    }

    private static Pen CreateDashedPen(Color color, double thickness)
    {
        var pen = new Pen(Freeze(new SolidColorBrush(color)), thickness)
        {
            DashStyle = new DashStyle([5, 4], 0),
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        return pen;
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        if (freezable.CanFreeze) freezable.Freeze();
        return freezable;
    }
}
