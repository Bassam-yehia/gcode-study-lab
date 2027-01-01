namespace GCodeStudyLab.Models;

public enum SegmentKind
{
    Rapid,
    LinearCut,
    ArcCW,
    ArcCCW,
    Drill
}

public enum LineCategory
{
    Empty,
    CommentOnly,
    Rapid,
    Cut,
    Setup,
    MachineControl,
    Warning
}

public readonly record struct Point2D(double X, double Y);

public readonly record struct MachineState(
    double X,
    double Y,
    double Z,
    string MotionMode,
    bool IsAbsolute,
    bool IsMillimeters,
    string Plane,
    double FeedRate,
    double SpindleRpm,
    bool SpindleOn,
    string SpindleDirection,
    bool CoolantOn,
    int ToolNumber)
{
    public static MachineState Initial => new(
        X: 0,
        Y: 0,
        Z: 5,
        MotionMode: "G00",
        IsAbsolute: true,
        IsMillimeters: true,
        Plane: "G17",
        FeedRate: 100,
        SpindleRpm: 0,
        SpindleOn: false,
        SpindleDirection: "Off",
        CoolantOn: false,
        ToolNumber: 1);

    public string UnitLabel => IsMillimeters ? "mm" : "in";
    public string FeedUnitLabel => IsMillimeters ? "mm/min" : "in/min";
    public bool IsCuttingDepth => Z < 0;
}

public sealed record TokenExplanation(
    string Token,
    string Title,
    string Description,
    bool IsWarning = false);

public sealed record ToolpathSegment(
    int LineIndex,
    SegmentKind Kind,
    IReadOnlyList<Point2D> Points,
    double StartZ,
    double EndZ,
    double Length,
    Point2D? ArcCenter = null,
    double? ArcRadius = null);

public sealed record ParsedLine(
    int LineIndex,
    string RawText,
    LineCategory Category,
    string PlainSummary,
    string? CommentText,
    string? WarningMessage,
    IReadOnlyList<TokenExplanation> Tokens,
    ToolpathSegment? Segment,
    MachineState StateBefore,
    MachineState StateAfter)
{
    public int LineNumber => LineIndex + 1;
}

public sealed record ParseResult(
    IReadOnlyList<ParsedLine> Lines,
    IReadOnlyList<ToolpathSegment> Segments,
    MachineState FinalState,
    double MinX,
    double MaxX,
    double MinY,
    double MaxY,
    bool HasGeometry);

public sealed record StudyExample(
    string Name,
    string Subtitle,
    string Code)
{
    public override string ToString() => Name;
}

public sealed record GlossaryEntry(
    string Code,
    string Category,
    string Name,
    string Explanation,
    string Example);
