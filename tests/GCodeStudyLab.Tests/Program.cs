using GCodeStudyLab.Engine;
using GCodeStudyLab.Models;

var parser = new GCodeParser();
int passed = 0;
int failed = 0;

void Test(string name, Action body)
{
    try
    {
        body();
        passed++;
        Console.WriteLine($"  PASS  {name}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"  FAIL  {name}: {ex.Message}");
    }
}

void AssertTrue(bool cond, string msg)
{
    if (!cond) throw new Exception(msg);
}

void AssertNear(double actual, double expected, double tol = 0.05, string msg = "")
{
    if (Math.Abs(actual - expected) > tol)
        throw new Exception($"{msg} Expected {expected:0.###}, got {actual:0.###}");
}

Console.WriteLine("Running G-Code Study Lab parser tests...");

Test("G00 rapid & G01 linear cut coordinates and distance", () =>
{
    var r = parser.Parse("G21 G90\nG00 X10 Y20\nG01 X40 Y60 F300");
    AssertTrue(r.Segments.Count == 2, "Should have 2 segments");
    AssertTrue(r.Segments[0].Kind == SegmentKind.Rapid, "First segment rapid");
    AssertTrue(r.Segments[1].Kind == SegmentKind.LinearCut, "Second segment cut");
    AssertNear(r.Segments[1].Length, 50.0, 0.01, "3-4-5 triangle length");
    AssertTrue(r.Lines[2].PlainSummary.Contains("300"), "Summary includes feed rate");
    AssertTrue(r.Lines[2].PlainSummary.Contains("mm"), "Summary includes unit");
});

Test("G02 clockwise arc (I/J) midpoint quadrant", () =>
{
    // Start (0,10) -> End (10,0), center (0,0) via I0 J-10 => CW goes through (+7.07, +7.07)
    var r = parser.Parse("G00 X0 Y10\nG02 X10 Y0 I0 J-10");
    var arc = r.Segments[1];
    AssertTrue(arc.Kind == SegmentKind.ArcCW, "Segment is ArcCW");
    var mid = arc.Points[arc.Points.Count / 2];
    AssertNear(mid.X, 7.07, 0.25, "CW midpoint X");
    AssertNear(mid.Y, 7.07, 0.25, "CW midpoint Y");
    AssertNear(arc.Length, Math.PI * 5.0, 0.2, "Quarter circle length");
});

Test("G03 counter-clockwise arc (I/J) midpoint quadrant", () =>
{
    // Start (10,0) -> End (0,10), center (0,0) via I-10 J0 => CCW goes through (+7.07, +7.07)
    var r = parser.Parse("G00 X10 Y0\nG03 X0 Y10 I-10 J0");
    var arc = r.Segments[1];
    AssertTrue(arc.Kind == SegmentKind.ArcCCW, "Segment is ArcCCW");
    var mid = arc.Points[arc.Points.Count / 2];
    AssertNear(mid.X, 7.07, 0.25, "CCW midpoint X");
    AssertNear(mid.Y, 7.07, 0.25, "CCW midpoint Y");
});

Test("G02 full 360 degree circle with I/J", () =>
{
    var r = parser.Parse("G00 X20 Y10\nG02 X20 Y10 I0 J10");
    var arc = r.Segments[1];
    AssertNear(arc.Length, 2 * Math.PI * 10.0, 0.2, "Full circumference");
    AssertTrue(r.Lines[1].PlainSummary.Contains("360°"), "Summary mentions full 360 circle");
});

Test("G03 R-format minor vs major arc", () =>
{
    var minor = parser.Parse("G00 X10 Y0\nG03 X0 Y10 R10").Segments[1];
    var major = parser.Parse("G00 X10 Y0\nG03 X0 Y10 R-10").Segments[1];
    AssertNear(minor.Length, Math.PI * 5.0, 0.2, "Minor arc is quarter circle");
    AssertNear(major.Length, Math.PI * 15.0, 0.3, "Major arc is three-quarter circle");
});

Test("G90 absolute vs G91 relative coordinate math", () =>
{
    var r = parser.Parse("G90\nG00 X10 Y10\nG91\nG01 X5 Y-2\nG01 X5 Y0");
    AssertNear(r.FinalState.X, 20.0, 0.001, "Final X");
    AssertNear(r.FinalState.Y, 8.0, 0.001, "Final Y");
    AssertTrue(!r.FinalState.IsAbsolute, "Remains in G91");
});

Test("G20 inches mode label adaptation", () =>
{
    var r = parser.Parse("G20\nG01 X2 Y0 F10");
    AssertTrue(!r.FinalState.IsMillimeters, "Millimeters flag false");
    AssertTrue(r.Lines[1].PlainSummary.Contains("in"), "Summary uses inches");
    AssertTrue(r.Lines[1].PlainSummary.Contains("in/min"), "Summary uses in/min");
});

Test("Modal continuation inherits active G01", () =>
{
    var r = parser.Parse("G01 X10 Y0 F200\nX20 Y10");
    AssertTrue(r.Segments.Count == 2, "Both lines create segments");
    AssertTrue(r.Segments[1].Kind == SegmentKind.LinearCut, "Second line stays LinearCut");
    AssertTrue(r.Lines[1].PlainSummary.StartsWith("Continuing G01"), "Summary explains modal continuation");
});

Test("Comments, N numbers, O numbers, and % delimiter", () =>
{
    var r = parser.Parse("%\nO1001 (Demo Part)\nN10 G00 X5 Y5 ; move fast");
    AssertTrue(r.Lines.Count == 3, "Line count preserved 1:1");
    AssertTrue(r.Lines[0].Category == LineCategory.Setup, "% delimiter handled");
    AssertTrue(r.Lines[1].CommentText == "Demo Part", "Paren comment captured");
    AssertTrue(r.Lines[2].CommentText == "move fast", "Semicolon comment captured");
    AssertNear(r.FinalState.X, 5.0, 0.001, "Move executed after N10");
});

Test("M-codes update spindle and program end state", () =>
{
    var r = parser.Parse("M03 S1800\nM08\nM05\nM30");
    AssertTrue(r.Lines[0].StateAfter.SpindleOn && r.Lines[0].StateAfter.SpindleRpm == 1800, "M03 turns spindle on");
    AssertTrue(r.Lines[1].StateAfter.CoolantOn, "M08 turns coolant on");
    AssertTrue(!r.Lines[2].StateAfter.SpindleOn, "M05 turns spindle off");
    AssertTrue(!r.Lines[3].StateAfter.CoolantOn, "M30 turns coolant off");
});

Test("Friendly warnings for bad arc radius, missing I/J/R, and unknown code", () =>
{
    var r1 = parser.Parse("G00 X0 Y0\nG02 X30 Y0 R5");
    AssertTrue(r1.Lines[1].WarningMessage is not null, "Small radius emits warning");

    var r2 = parser.Parse("G00 X0 Y0\nG03 X10 Y10");
    AssertTrue(r2.Lines[1].WarningMessage is not null, "Missing I/J/R emits warning");

    var r3 = parser.Parse("G999 X10");
    AssertTrue(r3.Lines[0].WarningMessage is not null, "Unknown G-code emits warning");
});

Test("All 5 built-in study lessons parse cleanly with zero warnings", () =>
{
    AssertTrue(StudyExamples.All.Count == 5, "5 lessons exist");
    foreach (var lesson in StudyExamples.All)
    {
        var r = parser.Parse(lesson.Code);
        AssertTrue(r.HasGeometry, $"{lesson.Name} must have geometry");
        foreach (var line in r.Lines)
        {
            AssertTrue(line.WarningMessage is null, $"{lesson.Name} line {line.LineNumber} warning: {line.WarningMessage}");
        }
    }
});

Console.WriteLine($"\nResult: {passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;
