using System.Globalization;
using System.Text;
using GCodeStudyLab.Models;

namespace GCodeStudyLab.Engine;

public sealed class GCodeParser
{
    private readonly record struct ParsedWord(char Letter, double Value, string RawToken);

    private static readonly HashSet<char> KnownLetters = new()
    {
        'G', 'M', 'X', 'Y', 'Z', 'I', 'J', 'K', 'R', 'F', 'S', 'T', 'P', 'Q', 'N', 'O'
    };

    public ParseResult Parse(string? sourceText)
    {
        string text = sourceText ?? string.Empty;
        string[] rawLines = text
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Replace('\u2028', '\n')
            .Replace('\u2029', '\n')
            .Replace('\u0085', '\n')
            .Replace('\v', '\n')
            .Replace('\f', '\n')
            .Split('\n');

        var parsedLines = new List<ParsedLine>(rawLines.Length);
        var allSegments = new List<ToolpathSegment>();
        var state = MachineState.Initial;

        bool activeDrillCycle = false;
        double minX = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double minY = double.PositiveInfinity;
        double maxY = double.NegativeInfinity;

        for (int i = 0; i < rawLines.Length; i++)
        {
            string rawLine = rawLines[i];
            var stateBefore = state;
            var (codePart, commentText, commentWarning) = ExtractComments(rawLine);
            string trimmedCode = codePart.Trim();

            if (string.IsNullOrWhiteSpace(trimmedCode))
            {
                if (!string.IsNullOrWhiteSpace(commentText))
                {
                    var tokens = new List<TokenExplanation>
                    {
                        new("(comment)", "Note / Comment", $"Ignored by the machine. Author note: \"{commentText}\"")
                    };
                    parsedLines.Add(new ParsedLine(
                        i,
                        rawLine,
                        LineCategory.CommentOnly,
                        $"Comment (ignored by machine): {commentText}",
                        commentText,
                        commentWarning,
                        tokens,
                        null,
                        stateBefore,
                        state));
                }
                else
                {
                    parsedLines.Add(new ParsedLine(
                        i,
                        rawLine,
                        commentWarning is null ? LineCategory.Empty : LineCategory.Warning,
                        commentWarning is null
                            ? "Empty line — skipped by the machine."
                            : commentWarning,
                        null,
                        commentWarning,
                        Array.Empty<TokenExplanation>(),
                        null,
                        stateBefore,
                        state));
                }
                continue;
            }

            if (trimmedCode == "%")
            {
                parsedLines.Add(new ParsedLine(
                    i,
                    rawLine,
                    LineCategory.Setup,
                    "Program start/end marker (%). Used to frame the CNC file.",
                    commentText,
                    commentWarning,
                    new[] { new TokenExplanation("%", "Program Delimiter", "Marks the start or end boundary of a CNC tape/program file.") },
                    null,
                    stateBefore,
                    state));
                continue;
            }

            var words = Tokenize(trimmedCode, out var parseWarnings);
            if (commentWarning is not null)
                parseWarnings.Insert(0, commentWarning);

            if (words.Count == 0)
            {
                string warn = parseWarnings.Count > 0
                    ? string.Join(" ", parseWarnings)
                    : "Could not read any valid G-code words on this line.";
                parsedLines.Add(new ParsedLine(
                    i,
                    rawLine,
                    LineCategory.Warning,
                    warn,
                    commentText,
                    warn,
                    new[] { new TokenExplanation(trimmedCode, "Unrecognized Text", warn, IsWarning: true) },
                    null,
                    stateBefore,
                    state));
                continue;
            }

            // Collect parameters & modal changes for this line
            var tokenExplanations = new List<TokenExplanation>();
            bool hasExplicitMotion = false;
            bool isHomeReturn = false;
            bool isDwell = false;
            bool isDrillCommand = false;
            string? drillCode = null;
            bool cancelCycle = false;

            double? xVal = null, yVal = null, zVal = null;
            double? iVal = null, jVal = null, rVal = null;
            double? fVal = null, sVal = null, tVal = null, pVal = null;

            bool hasSetupCode = false;
            bool hasMachineControl = false;
            var notes = new List<string>();
            bool hasWarning = parseWarnings.Count > 0;

            foreach (var word in words)
            {
                switch (word.Letter)
                {
                    case 'G':
                    {
                        string norm = GCodeDictionary.NormalizeCode('G', word.Value);
                        if (GCodeDictionary.TryGetCode(norm, out var def))
                        {
                            tokenExplanations.Add(new TokenExplanation(word.RawToken, $"{def.Code} — {def.Title}", def.Description));
                        }
                        else
                        {
                            string msg = $"Unknown or unsupported G-code: {word.RawToken}.";
                            parseWarnings.Add(msg);
                            hasWarning = true;
                            tokenExplanations.Add(new TokenExplanation(word.RawToken, "Unknown G-Code", msg, IsWarning: true));
                        }

                        switch (norm)
                        {
                            case "G00":
                                state = state with { MotionMode = "G00" };
                                hasExplicitMotion = true;
                                activeDrillCycle = false;
                                break;
                            case "G01":
                                state = state with { MotionMode = "G01" };
                                hasExplicitMotion = true;
                                activeDrillCycle = false;
                                break;
                            case "G02":
                                state = state with { MotionMode = "G02" };
                                hasExplicitMotion = true;
                                activeDrillCycle = false;
                                break;
                            case "G03":
                                state = state with { MotionMode = "G03" };
                                hasExplicitMotion = true;
                                activeDrillCycle = false;
                                break;
                            case "G04":
                                isDwell = true;
                                hasSetupCode = true;
                                break;
                            case "G17":
                                state = state with { Plane = "G17" };
                                hasSetupCode = true;
                                notes.Add("Use XY flat plane");
                                break;
                            case "G18":
                                state = state with { Plane = "G18" };
                                hasSetupCode = true;
                                notes.Add("Use XZ vertical plane");
                                break;
                            case "G19":
                                state = state with { Plane = "G19" };
                                hasSetupCode = true;
                                notes.Add("Use YZ vertical plane");
                                break;
                            case "G20":
                                state = state with { IsMillimeters = false };
                                hasSetupCode = true;
                                notes.Add("Use inches (in)");
                                break;
                            case "G21":
                                state = state with { IsMillimeters = true };
                                hasSetupCode = true;
                                notes.Add("Use millimeters (mm)");
                                break;
                            case "G28":
                                isHomeReturn = true;
                                activeDrillCycle = false;
                                break;
                            case "G40":
                                hasSetupCode = true;
                                notes.Add("Cancel cutter radius compensation");
                                break;
                            case "G41":
                                hasSetupCode = true;
                                notes.Add("Offset cutter to the left");
                                break;
                            case "G42":
                                hasSetupCode = true;
                                notes.Add("Offset cutter to the right");
                                break;
                            case "G43":
                                hasSetupCode = true;
                                notes.Add("Apply tool length offset");
                                break;
                            case "G49":
                                hasSetupCode = true;
                                notes.Add("Cancel tool length offset");
                                break;
                            case "G54":
                            case "G55":
                            case "G56":
                            case "G57":
                            case "G58":
                            case "G59":
                                hasSetupCode = true;
                                notes.Add($"Select work offset {norm}");
                                break;
                            case "G80":
                                activeDrillCycle = false;
                                cancelCycle = true;
                                hasSetupCode = true;
                                notes.Add("Cancel drilling cycle");
                                break;
                            case "G81":
                            case "G83":
                                activeDrillCycle = true;
                                isDrillCommand = true;
                                drillCode = norm;
                                state = state with { MotionMode = norm };
                                break;
                            case "G90":
                                state = state with { IsAbsolute = true };
                                hasSetupCode = true;
                                notes.Add("Absolute coordinates (from 0, 0)");
                                break;
                            case "G91":
                                state = state with { IsAbsolute = false };
                                hasSetupCode = true;
                                notes.Add("Relative coordinates (from current spot)");
                                break;
                        }
                        break;
                    }
                    case 'M':
                    {
                        hasMachineControl = true;
                        string norm = GCodeDictionary.NormalizeCode('M', word.Value);
                        if (GCodeDictionary.TryGetCode(norm, out var def))
                        {
                            tokenExplanations.Add(new TokenExplanation(word.RawToken, $"{def.Code} — {def.Title}", def.Description));
                        }
                        else
                        {
                            string msg = $"Unknown or unsupported M-code: {word.RawToken}.";
                            parseWarnings.Add(msg);
                            hasWarning = true;
                            tokenExplanations.Add(new TokenExplanation(word.RawToken, "Unknown M-Code", msg, IsWarning: true));
                        }

                        switch (norm)
                        {
                            case "M00":
                                notes.Add("Pause program until resumed");
                                break;
                            case "M01":
                                notes.Add("Optional pause");
                                break;
                            case "M02":
                                state = state with { SpindleOn = false, SpindleDirection = "Off", CoolantOn = false };
                                notes.Add("End program");
                                break;
                            case "M03":
                                state = state with { SpindleOn = true, SpindleDirection = "CW" };
                                notes.Add("Start spindle clockwise");
                                break;
                            case "M04":
                                state = state with { SpindleOn = true, SpindleDirection = "CCW" };
                                notes.Add("Start spindle counter-clockwise");
                                break;
                            case "M05":
                                state = state with { SpindleOn = false, SpindleDirection = "Off" };
                                notes.Add("Stop spindle");
                                break;
                            case "M06":
                                notes.Add("Perform tool change");
                                break;
                            case "M08":
                                state = state with { CoolantOn = true };
                                notes.Add("Turn coolant on");
                                break;
                            case "M09":
                                state = state with { CoolantOn = false };
                                notes.Add("Turn coolant off");
                                break;
                            case "M30":
                                state = state with { SpindleOn = false, SpindleDirection = "Off", CoolantOn = false };
                                notes.Add("End program and rewind to start");
                                break;
                        }
                        break;
                    }
                    case 'X':
                        xVal = word.Value;
                        break;
                    case 'Y':
                        yVal = word.Value;
                        break;
                    case 'Z':
                        zVal = word.Value;
                        break;
                    case 'I':
                        iVal = word.Value;
                        break;
                    case 'J':
                        jVal = word.Value;
                        break;
                    case 'R':
                        rVal = word.Value;
                        break;
                    case 'F':
                        fVal = word.Value;
                        state = state with { FeedRate = word.Value };
                        break;
                    case 'S':
                        sVal = word.Value;
                        state = state with { SpindleRpm = word.Value };
                        break;
                    case 'T':
                        tVal = word.Value;
                        state = state with { ToolNumber = (int)Math.Round(word.Value) };
                        break;
                    case 'P':
                        pVal = word.Value;
                        break;
                    case 'O':
                        hasSetupCode = true;
                        notes.Add($"Program ID O{FormatNumber(word.Value)}");
                        break;
                }

                if (word.Letter is not ('G' or 'M'))
                {
                    if (!KnownLetters.Contains(word.Letter))
                    {
                        string msg = $"Unknown word '{word.RawToken}'.";
                        parseWarnings.Add(msg);
                        hasWarning = true;
                        tokenExplanations.Add(new TokenExplanation(word.RawToken, "Unknown Word", msg, IsWarning: true));
                    }
                    else
                    {
                        var desc = GCodeDictionary.DescribeWord(word.Letter, word.Value, state.IsAbsolute, state.UnitLabel, state.FeedUnitLabel);
                        tokenExplanations.Add(new TokenExplanation(word.RawToken, desc.Title, desc.Description));
                    }
                }
            }

            // Compute motion if coordinates exist, or G28, or active drill cycle
            bool hasAxisWords = xVal.HasValue || yVal.HasValue || zVal.HasValue;
            bool hasArcWords = iVal.HasValue || jVal.HasValue || rVal.HasValue;
            ToolpathSegment? segment = null;
            LineCategory category;
            string summary;

            double startX = stateBefore.X;
            double startY = stateBefore.Y;
            double startZ = stateBefore.Z;

            if (isHomeReturn)
            {
                double targetX = 0, targetY = 0, targetZ = 0;
                double dist = Distance2D(startX, startY, targetX, targetY);
                var pts = new[] { new Point2D(startX, startY), new Point2D(targetX, targetY) };
                segment = new ToolpathSegment(i, SegmentKind.Rapid, pts, startZ, targetZ, dist);
                state = state with { X = targetX, Y = targetY, Z = targetZ };
                category = LineCategory.Rapid;
                summary = $"Return home (G28) to ({Fmt(targetX)}, {Fmt(targetY)}, {Fmt(targetZ)}) {state.UnitLabel}.";
            }
            else if (isDrillCommand || (activeDrillCycle && (xVal.HasValue || yVal.HasValue) && !cancelCycle))
            {
                double targetX = ComputeTarget(stateBefore.X, xVal, state.IsAbsolute);
                double targetY = ComputeTarget(stateBefore.Y, yVal, state.IsAbsolute);
                double targetZ = zVal.HasValue ? ComputeTarget(stateBefore.Z, zVal, state.IsAbsolute) : stateBefore.Z;
                double travelDist = Distance2D(startX, startY, targetX, targetY);

                var pts = new List<Point2D> { new Point2D(targetX, targetY) };
                segment = new ToolpathSegment(i, SegmentKind.Drill, pts, startZ, targetZ, travelDist);
                state = state with { X = targetX, Y = targetY, Z = targetZ };
                category = LineCategory.Cut;

                string label = drillCode == "G83" || state.MotionMode == "G83" ? "Peck drill (G83)" : "Drill hole (G81)";
                summary = $"{label} at ({Fmt(targetX)}, {Fmt(targetY)}) {state.UnitLabel}";
                if (zVal.HasValue)
                    summary += $" down to Z {Fmt(targetZ)}";
                if (rVal.HasValue)
                    summary += $", retract to R {Fmt(rVal.Value)}";
                summary += ".";
            }
            else if (isDwell)
            {
                category = LineCategory.Setup;
                summary = pVal.HasValue
                    ? $"Pause (G04) for {Fmt(pVal.Value)} (machine dwell parameter P)."
                    : "Pause (G04) — no duration P specified.";
            }
            else if (hasAxisWords || hasArcWords || (hasExplicitMotion && !hasSetupCode))
            {
                string mode = state.MotionMode;
                bool isContinuation = !hasExplicitMotion && hasAxisWords;
                double targetX = ComputeTarget(stateBefore.X, xVal, state.IsAbsolute);
                double targetY = ComputeTarget(stateBefore.Y, yVal, state.IsAbsolute);
                double targetZ = ComputeTarget(stateBefore.Z, zVal, state.IsAbsolute);
                string unit = state.UnitLabel;

                if (mode == "G00")
                {
                    double dist = Distance2D(startX, startY, targetX, targetY);
                    var pts = new[] { new Point2D(startX, startY), new Point2D(targetX, targetY) };
                    segment = new ToolpathSegment(i, SegmentKind.Rapid, pts, startZ, targetZ, dist);
                    state = state with { X = targetX, Y = targetY, Z = targetZ };
                    category = LineCategory.Rapid;

                    string prefix = isContinuation ? "Continuing G00 (Rapid Move): " : "Rapid move (G00): ";
                    if (dist < 1e-6 && Math.Abs(targetZ - startZ) > 1e-6)
                    {
                        string dir = targetZ > startZ ? "Lift tool" : "Lower tool";
                        summary = $"{prefix}{dir} from Z {Fmt(startZ)} to Z {Fmt(targetZ)} {unit} at ({Fmt(targetX)}, {Fmt(targetY)}).";
                    }
                    else
                    {
                        summary = $"{prefix}move quickly from ({Fmt(startX)}, {Fmt(startY)}) to ({Fmt(targetX)}, {Fmt(targetY)}) {unit}";
                        if (Math.Abs(targetZ - startZ) > 1e-6)
                            summary += $", Z {Fmt(startZ)} → {Fmt(targetZ)}";
                        summary += $" (distance {Fmt(dist)} {unit}).";
                    }
                }
                else if (mode == "G01")
                {
                    double dist = Distance2D(startX, startY, targetX, targetY);
                    var pts = new[] { new Point2D(startX, startY), new Point2D(targetX, targetY) };
                    segment = new ToolpathSegment(i, SegmentKind.LinearCut, pts, startZ, targetZ, dist);
                    state = state with { X = targetX, Y = targetY, Z = targetZ };
                    category = LineCategory.Cut;

                    string prefix = isContinuation ? "Continuing G01 (Linear Cut): " : "Straight cut (G01): ";
                    if (dist < 1e-6 && Math.Abs(targetZ - startZ) > 1e-6)
                    {
                        string verb = targetZ < startZ ? "plunge down" : "retract up";
                        summary = $"{prefix}{verb} from Z {Fmt(startZ)} to Z {Fmt(targetZ)} {unit} at feed {Fmt(state.FeedRate)} {state.FeedUnitLabel}.";
                    }
                    else
                    {
                        summary = $"{prefix}cut from ({Fmt(startX)}, {Fmt(startY)}) to ({Fmt(targetX)}, {Fmt(targetY)}) {unit} at F{Fmt(state.FeedRate)} {state.FeedUnitLabel}";
                        if (Math.Abs(targetZ - startZ) > 1e-6)
                            summary += $", Z {Fmt(startZ)} → {Fmt(targetZ)}";
                        summary += $" (length {Fmt(dist)} {unit}).";
                    }
                }
                else if (mode is "G02" or "G03")
                {
                    bool clockwise = mode == "G02";
                    var arcResult = BuildArc(
                        startX, startY, targetX, targetY,
                        iVal, jVal, rVal,
                        clockwise, unit);

                    if (arcResult.Error is not null)
                    {
                        parseWarnings.Add(arcResult.Error);
                        hasWarning = true;
                        category = LineCategory.Warning;
                        summary = arcResult.Error;
                    }
                    else
                    {
                        segment = new ToolpathSegment(
                            i,
                            clockwise ? SegmentKind.ArcCW : SegmentKind.ArcCCW,
                            arcResult.Points!,
                            startZ,
                            targetZ,
                            arcResult.Length,
                            arcResult.Center,
                            arcResult.Radius);
                        state = state with { X = targetX, Y = targetY, Z = targetZ };
                        category = LineCategory.Cut;

                        string dirLabel = clockwise ? "clockwise (G02)" : "counter-clockwise (G03)";
                        string prefix = isContinuation ? $"Continuing {dirLabel} arc: " : $"Arc cut {dirLabel}: ";
                        if (arcResult.IsFullCircle)
                        {
                            summary = $"{prefix}full 360° circle around ({Fmt(arcResult.Center!.Value.X)}, {Fmt(arcResult.Center.Value.Y)}) with radius {Fmt(arcResult.Radius!.Value)} {unit} (length {Fmt(arcResult.Length)} {unit}).";
                        }
                        else
                        {
                            summary = $"{prefix}from ({Fmt(startX)}, {Fmt(startY)}) to ({Fmt(targetX)}, {Fmt(targetY)}) around ({Fmt(arcResult.Center!.Value.X)}, {Fmt(arcResult.Center.Value.Y)}), radius {Fmt(arcResult.Radius!.Value)} {unit} (length {Fmt(arcResult.Length)} {unit}).";
                        }
                    }
                }
                else
                {
                    category = hasSetupCode ? LineCategory.Setup : LineCategory.MachineControl;
                    summary = notes.Count > 0 ? string.Join("; ", notes) + "." : "Updated machine state.";
                }
            }
            else
            {
                if (fVal.HasValue && !hasSetupCode && !hasMachineControl)
                    notes.Add($"Set feed rate to {Fmt(fVal.Value)} {state.FeedUnitLabel}");
                if (sVal.HasValue && !hasMachineControl)
                    notes.Add($"Set spindle speed to {Fmt(sVal.Value)} RPM");
                else if (sVal.HasValue && hasMachineControl)
                    notes.Add($"speed {Fmt(sVal.Value)} RPM");
                if (tVal.HasValue)
                    notes.Add($"select tool #{(int)Math.Round(tVal.Value)}");

                category = hasMachineControl ? LineCategory.MachineControl : LineCategory.Setup;
                summary = notes.Count > 0
                    ? char.ToUpper(notes[0][0]) + notes[0][1..] + (notes.Count > 1 ? ", " + string.Join(", ", notes.Skip(1)) : string.Empty) + "."
                    : "Updated machine settings.";
            }

            if (segment is not null)
            {
                allSegments.Add(segment);
                foreach (var pt in segment.Points)
                {
                    if (pt.X < minX) minX = pt.X;
                    if (pt.X > maxX) maxX = pt.X;
                    if (pt.Y < minY) minY = pt.Y;
                    if (pt.Y > maxY) maxY = pt.Y;
                }
            }

            if (!string.IsNullOrWhiteSpace(commentText))
            {
                tokenExplanations.Add(new TokenExplanation("(note)", "Comment", commentText));
            }

            if (hasWarning)
                category = segment is null ? LineCategory.Warning : category;

            string? combinedWarning = parseWarnings.Count > 0 ? string.Join(" ", parseWarnings) : null;

            parsedLines.Add(new ParsedLine(
                i,
                rawLine,
                category,
                summary,
                commentText,
                combinedWarning,
                tokenExplanations,
                segment,
                stateBefore,
                state));
        }

        bool hasGeometry = allSegments.Count > 0 && !double.IsInfinity(minX);
        if (!hasGeometry)
        {
            minX = -10; maxX = 60;
            minY = -10; maxY = 50;
        }

        return new ParseResult(parsedLines, allSegments, state, minX, maxX, minY, maxY, hasGeometry);
    }

    private readonly record struct ArcBuildResult(
        IReadOnlyList<Point2D>? Points,
        Point2D? Center,
        double? Radius,
        double Length,
        bool IsFullCircle,
        string? Error);

    private static ArcBuildResult BuildArc(
        double sx, double sy,
        double ex, double ey,
        double? iOffset, double? jOffset,
        double? rParam,
        bool clockwise,
        string unit)
    {
        double cx, cy, radius;
        bool isFullCircle = false;

        if (iOffset.HasValue || jOffset.HasValue)
        {
            cx = sx + (iOffset ?? 0);
            cy = sy + (jOffset ?? 0);
            radius = Distance2D(sx, sy, cx, cy);
            if (radius < 1e-6)
                return new ArcBuildResult(null, null, null, 0, false, "Arc has zero radius because I and J both point to the start position.");

            double endDist = Distance2D(ex, ey, cx, cy);
            if (Math.Abs(endDist - radius) > Math.Max(0.1, radius * 0.05))
            {
                // Still draw smoothly to avoid losing student's sketch, only slightly off
            }

            if (Distance2D(sx, sy, ex, ey) < 1e-4)
                isFullCircle = true;
        }
        else if (rParam.HasValue)
        {
            double rAbs = Math.Abs(rParam.Value);
            if (rAbs < 1e-6)
                return new ArcBuildResult(null, null, null, 0, false, "Arc radius R must be greater than zero.");

            double dx = ex - sx;
            double dy = ey - sy;
            double chord = Math.Sqrt(dx * dx + dy * dy);
            if (chord < 1e-4)
                return new ArcBuildResult(null, null, null, 0, false, "Full 360° circles require I and J center offsets (R cannot define a full circle).");

            if (chord > 2.0 * rAbs + 1e-5)
                return new ArcBuildResult(null, null, null, 0, false, $"Arc radius R={Fmt(rAbs)} {unit} is too small for the distance between points ({Fmt(chord)} {unit}). Radius must be at least {Fmt(chord / 2.0)} {unit}.");

            double halfChord = chord / 2.0;
            double h = Math.Sqrt(Math.Max(0.0, rAbs * rAbs - halfChord * halfChord));
            double midX = (sx + ex) / 2.0;
            double midY = (sy + ey) / 2.0;

            // Left-hand normal to vector (dx, dy)
            double nx = -dy / chord;
            double ny = dx / chord;

            // Standard CNC rule:
            // For G03 (CCW): R > 0 picks center to the left (minor arc), R < 0 picks right (major arc)
            // For G02 (CW):  R > 0 picks center to the right (minor arc), R < 0 picks left (major arc)
            double sign = clockwise
                ? (rParam.Value >= 0 ? -1.0 : 1.0)
                : (rParam.Value >= 0 ? 1.0 : -1.0);

            cx = midX + sign * h * nx;
            cy = midY + sign * h * ny;
            radius = rAbs;
        }
        else
        {
            return new ArcBuildResult(null, null, null, 0, false, "Arc move needs either center offsets (I / J) or a radius (R).");
        }

        double startAngle = Math.Atan2(sy - cy, sx - cx);
        double endAngle = Math.Atan2(ey - cy, ex - cx);
        double sweep;

        if (isFullCircle)
        {
            sweep = clockwise ? -2.0 * Math.PI : 2.0 * Math.PI;
        }
        else
        {
            sweep = endAngle - startAngle;
            if (clockwise)
            {
                while (sweep >= 0) sweep -= 2.0 * Math.PI;
                if (sweep < -2.0 * Math.PI + 1e-6) sweep += 2.0 * Math.PI;
            }
            else
            {
                while (sweep <= 0) sweep += 2.0 * Math.PI;
                if (sweep > 2.0 * Math.PI - 1e-6) sweep -= 2.0 * Math.PI;
            }
        }

        int steps = Math.Max(16, (int)Math.Ceiling(Math.Abs(sweep) / (Math.PI / 60.0))); // ~3 deg per step
        var pts = new List<Point2D>(steps + 1);
        double endRadius = isFullCircle ? radius : Distance2D(ex, ey, cx, cy);

        for (int k = 0; k <= steps; k++)
        {
            double t = (double)k / steps;
            double angle = startAngle + sweep * t;
            double r = radius + (endRadius - radius) * t;
            pts.Add(new Point2D(cx + r * Math.Cos(angle), cy + r * Math.Sin(angle)));
        }

        // Snap exact endpoints
        pts[0] = new Point2D(sx, sy);
        pts[^1] = new Point2D(ex, ey);

        double arcLength = Math.Abs(sweep) * ((radius + endRadius) * 0.5);
        return new ArcBuildResult(pts, new Point2D(cx, cy), radius, arcLength, isFullCircle, null);
    }

    private static (string CodePart, string? CommentText, string? Warning) ExtractComments(string line)
    {
        var code = new StringBuilder();
        var comments = new List<string>();
        bool inParen = false;
        var currentComment = new StringBuilder();
        string? warning = null;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == ';' && !inParen)
            {
                string rest = line[(i + 1)..].Trim();
                if (!string.IsNullOrEmpty(rest))
                    comments.Add(rest);
                break;
            }

            if (c == '(' && !inParen)
            {
                inParen = true;
                currentComment.Clear();
                continue;
            }

            if (c == ')' && inParen)
            {
                inParen = false;
                string note = currentComment.ToString().Trim();
                if (!string.IsNullOrEmpty(note))
                    comments.Add(note);
                continue;
            }

            if (inParen)
                currentComment.Append(c);
            else
                code.Append(c);
        }

        if (inParen)
        {
            warning = "Unclosed comment '(' on this line — add a closing ')'.";
            string note = currentComment.ToString().Trim();
            if (!string.IsNullOrEmpty(note))
                comments.Add(note);
        }

        string? combinedComment = comments.Count > 0 ? string.Join(" | ", comments) : null;
        return (code.ToString(), combinedComment, warning);
    }

    private static List<ParsedWord> Tokenize(string code, out List<string> warnings)
    {
        warnings = new List<string>();
        var list = new List<ParsedWord>();
        int i = 0;

        while (i < code.Length)
        {
            while (i < code.Length && char.IsWhiteSpace(code[i])) i++;
            if (i >= code.Length) break;

            char ch = code[i];
            if (!char.IsLetter(ch))
            {
                int start = i;
                while (i < code.Length && !char.IsWhiteSpace(code[i]) && !char.IsLetter(code[i])) i++;
                string bad = code[start..i];
                warnings.Add($"Unexpected text '{bad}' (expected a letter like G, M, X, Y, Z).");
                continue;
            }

            char letter = char.ToUpperInvariant(ch);
            int tokenStart = i;
            i++;

            while (i < code.Length && char.IsWhiteSpace(code[i])) i++;

            int numStart = i;
            bool hasDigit = false;
            while (i < code.Length && (char.IsDigit(code[i]) || code[i] is '.' or '+' or '-'))
            {
                if (char.IsDigit(code[i])) hasDigit = true;
                i++;
            }

            string numStr = code[numStart..i];
            string rawToken = code[tokenStart..i].Replace(" ", string.Empty);

            if (!hasDigit || !double.TryParse(numStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
            {
                warnings.Add($"Letter '{letter}' is missing a valid number (for example: {letter}10).");
                continue;
            }

            list.Add(new ParsedWord(letter, val, rawToken));
        }

        return list;
    }

    private static double ComputeTarget(double current, double? param, bool isAbsolute)
    {
        if (!param.HasValue) return current;
        return isAbsolute ? param.Value : current + param.Value;
    }

    private static double Distance2D(double x1, double y1, double x2, double y2)
    {
        double dx = x2 - x1;
        double dy = y2 - y1;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static string Fmt(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string FormatNumber(double value) =>
        Math.Abs(value - Math.Truncate(value)) < 0.0001
            ? ((int)Math.Truncate(value)).ToString(CultureInfo.InvariantCulture)
            : value.ToString("0.###", CultureInfo.InvariantCulture);
}
