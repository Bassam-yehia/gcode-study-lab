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

Test("NormalizeLineEndings handles LF, CR, CRLF, Unicode separators, and NBSP", () =>
{
    string input = "G21\nG90\rG00\u00A0X10\r\nG01 X20\u2028G01 Y10\u2029M05\u0085M30";
    string actual = GCodeTextFormatter.NormalizeLineEndings(input);
    string expected = "G21\r\nG90\r\nG00 X10\r\nG01 X20\r\nG01 Y10\r\nM05\r\nM30";
    AssertTrue(actual == expected, $"Unexpected normalized output: {actual.Replace("\r", "\\r").Replace("\n", "\\n")}");
});

Test("ChooseBestClipboardText recovers multi-line G-code from HTML and rejects mismatched HTML", () =>
{
    string plain = "G21 G90 ; setup G00 X10 Y10 G01 X50 Y10";
    string matchingHtml = "Version:0.9\r\n<!--StartFragment--><pre>G21 G90 ; setup<br>G00 X10 Y10<br>G01 X50 Y10</pre><!--EndFragment-->";
    string recovered = GCodeTextFormatter.ChooseBestClipboardText(plain, matchingHtml);
    AssertTrue(recovered.Contains('\n'), "Should recover newlines from matching HTML fragment");
    AssertTrue(recovered.Split('\n').Length == 3, $"Expected 3 lines, got {recovered.Split('\n').Length}");

    string mismatchedHtml = "<!--StartFragment--><div>G21 G90<br>M30</div><!--EndFragment-->";
    string rejected = GCodeTextFormatter.ChooseBestClipboardText(plain, mismatchedHtml);
    AssertTrue(rejected == plain, "Should reject mismatched HTML and keep plain text");
});

Test("FormatForEditor splits flattened N-numbered G-code cleanly", () =>
{
    string input = "N10 G21 G90 N20 G00 X10 Y10 N30 G01 X50 Y10 F300 N40 M30";
    string[] lines = GCodeTextFormatter.FormatForEditor(input).Split("\r\n");
    AssertTrue(lines.Length == 4, $"Expected 4 lines, got {lines.Length}: {string.Join(" | ", lines)}");
    AssertTrue(lines[0] == "N10 G21 G90", $"Line 0 mismatch: {lines[0]}");
    AssertTrue(lines[1] == "N20 G00 X10 Y10", $"Line 1 mismatch: {lines[1]}");
    AssertTrue(lines[2] == "N30 G01 X50 Y10 F300", $"Line 2 mismatch: {lines[2]}");
    AssertTrue(lines[3] == "N40 M30", $"Line 3 mismatch: {lines[3]}");
});

Test("FormatForEditor splits unnumbered flattened and compact no-space G-code", () =>
{
    string input = "% O1001 (Square) G21 G90 G17 M03 S1200 G00 Z5 G00 X10 Y10 G01 Z-2 F150 G01 X60 Y10 F300 M30 %";
    string[] lines = GCodeTextFormatter.FormatForEditor(input).Split("\r\n");
    AssertTrue(lines[0] == "%", $"Expected opening %, got: {lines[0]}");
    AssertTrue(lines[1] == "O1001 (Square)", $"Expected program header, got: {lines[1]}");
    AssertTrue(lines[2] == "G21 G90 G17", $"Expected setup line, got: {lines[2]}");
    AssertTrue(lines[3] == "M03 S1200", $"Expected spindle line, got: {lines[3]}");
    AssertTrue(lines[^2] == "M30", $"Expected M30, got: {lines[^2]}");
    AssertTrue(lines[^1] == "%", $"Expected closing %, got: {lines[^1]}");

    string compact = "G00X10Y10G01X50Y10F300M30";
    string[] compactLines = GCodeTextFormatter.FormatForEditor(compact).Split("\r\n");
    AssertTrue(compactLines.Length == 3, $"Expected 3 compact lines, got {compactLines.Length}: {string.Join(" | ", compactLines)}");
    AssertTrue(compactLines[0] == "G00X10Y10", $"Compact line 0 mismatch: {compactLines[0]}");
    AssertTrue(compactLines[1] == "G01X50Y10F300", $"Compact line 1 mismatch: {compactLines[1]}");
    AssertTrue(compactLines[2] == "M30", $"Compact line 2 mismatch: {compactLines[2]}");
});

Test("FormatForEditor splits flattened modal continuation and drill pattern", () =>
{
    string modal = "G21 G90 G00 X10 Y10 G01 X50 Y10 F300 X50 Y40 X10 Y40 X10 Y10 M30";
    string[] modalLines = GCodeTextFormatter.FormatForEditor(modal).Split("\r\n");
    AssertTrue(modalLines.Length == 7, $"Expected 7 modal lines, got {modalLines.Length}: {string.Join(" | ", modalLines)}");
    AssertTrue(modalLines[2] == "G01 X50 Y10 F300", $"Modal line 2 mismatch: {modalLines[2]}");
    AssertTrue(modalLines[3] == "X50 Y40", $"Modal line 3 mismatch: {modalLines[3]}");
    AssertTrue(modalLines[4] == "X10 Y40", $"Modal line 4 mismatch: {modalLines[4]}");
    AssertTrue(modalLines[5] == "X10 Y10", $"Modal line 5 mismatch: {modalLines[5]}");
    AssertTrue(modalLines[6] == "M30", $"Modal line 6 mismatch: {modalLines[6]}");

    string drill = "G81 X10 Y10 Z-8 R2 F120 X60 Y10 X60 Y50 G80";
    string[] drillLines = GCodeTextFormatter.FormatForEditor(drill).Split("\r\n");
    AssertTrue(drillLines.Length == 4, $"Expected 4 drill lines, got {drillLines.Length}: {string.Join(" | ", drillLines)}");
    AssertTrue(drillLines[0] == "G81 X10 Y10 Z-8 R2 F120", $"Drill line 0 mismatch: {drillLines[0]}");
    AssertTrue(drillLines[1] == "X60 Y10", $"Drill line 1 mismatch: {drillLines[1]}");
    AssertTrue(drillLines[2] == "X60 Y50", $"Drill line 2 mismatch: {drillLines[2]}");
    AssertTrue(drillLines[3] == "G80", $"Drill line 3 mismatch: {drillLines[3]}");
});

Test("FormatForEditor preserves valid single-line blocks and comments", () =>
{
    string[] singleLines =
    [
        "G90 G00 X10 Y10",
        "T01 M06",
        "M03 S1200",
        "(G00 X10 G01 X50)",
        "G01 X50 Y10 ; G00 X0 Y0"
    ];

    foreach (string line in singleLines)
    {
        string formatted = GCodeTextFormatter.FormatForEditor(line);
        AssertTrue(formatted == line, $"Valid single line was modified: '{line}' -> '{formatted}'");
    }
});

Test("Round-trip: all 5 flattened lessons re-split and parse identically", () =>
{
    foreach (var lesson in StudyExamples.All)
    {
        var originalLinesNoSemi = lesson.Code
            .Replace("\r\n", "\n")
            .Split('\n')
            .Select(l =>
            {
                int semi = l.IndexOf(';');
                return (semi >= 0 ? l[..semi] : l).Trim();
            })
            .Where(l => l.Length > 0)
            .ToArray();

        var expected = parser.Parse(string.Join("\n", originalLinesNoSemi));
        string flattened = string.Join(" ", originalLinesNoSemi);
        string reformatted = GCodeTextFormatter.FormatForEditor(flattened);
        var actual = parser.Parse(reformatted);

        AssertTrue(actual.Lines.Count > 1, $"{lesson.Name} should split back into multiple lines");
        foreach (var line in actual.Lines)
        {
            AssertTrue(line.WarningMessage is null, $"{lesson.Name} reformatted line {line.LineNumber} warning: {line.WarningMessage}");
        }
        AssertTrue(actual.Segments.Count == expected.Segments.Count,
            $"{lesson.Name} segment count mismatch: expected {expected.Segments.Count}, got {actual.Segments.Count}");
        AssertNear(actual.FinalState.X, expected.FinalState.X, 0.001, $"{lesson.Name} final X");
        AssertNear(actual.FinalState.Y, expected.FinalState.Y, 0.001, $"{lesson.Name} final Y");
        AssertNear(actual.FinalState.Z, expected.FinalState.Z, 0.001, $"{lesson.Name} final Z");
    }
});

Console.WriteLine($"\nResult: {passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;
