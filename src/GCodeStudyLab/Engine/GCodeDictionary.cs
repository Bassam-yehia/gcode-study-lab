using System.Globalization;

namespace GCodeStudyLab.Engine;

public readonly record struct CodeDefinition(string Code, string Title, string Description);

public static class GCodeDictionary
{
    private static readonly Dictionary<string, CodeDefinition> Codes = new(StringComparer.OrdinalIgnoreCase)
    {
        // Motion
        ["G00"] = new("G00", "Rapid Move", "Moves the tool quickly in a straight line to position it without cutting."),
        ["G01"] = new("G01", "Linear Cut", "Moves the tool in a straight line at the active feed rate (F) to cut material."),
        ["G02"] = new("G02", "Clockwise Arc", "Cuts a smooth circular arc clockwise (CW) around a center (I/J) or radius (R)."),
        ["G03"] = new("G03", "Counter-Clockwise Arc", "Cuts a smooth circular arc counter-clockwise (CCW) around a center (I/J) or radius (R)."),
        ["G04"] = new("G04", "Dwell (Pause)", "Pauses the machine for a short time set by P (milliseconds or seconds)."),
        ["G28"] = new("G28", "Return Home", "Moves the tool rapidly back to the machine home / reference position (0, 0, 0)."),

        // Plane, Units & Coordinates
        ["G17"] = new("G17", "XY Plane", "Sets the working plane to X-Y (standard flat CNC milling / 2D arcs)."),
        ["G18"] = new("G18", "XZ Plane", "Sets the working plane to X-Z (arcs bend vertically along X and Z)."),
        ["G19"] = new("G19", "YZ Plane", "Sets the working plane to Y-Z (arcs bend vertically along Y and Z)."),
        ["G20"] = new("G20", "Inches Mode", "All coordinates and feed rates after this line use inches (in)."),
        ["G21"] = new("G21", "Millimeters Mode", "All coordinates and feed rates after this line use millimeters (mm)."),
        ["G54"] = new("G54", "Work Offset 1", "Uses Work Coordinate System 1 as the part origin (0, 0, 0)."),
        ["G55"] = new("G55", "Work Offset 2", "Uses Work Coordinate System 2 as the part origin."),
        ["G56"] = new("G56", "Work Offset 3", "Uses Work Coordinate System 3 as the part origin."),
        ["G57"] = new("G57", "Work Offset 4", "Uses Work Coordinate System 4 as the part origin."),
        ["G58"] = new("G58", "Work Offset 5", "Uses Work Coordinate System 5 as the part origin."),
        ["G59"] = new("G59", "Work Offset 6", "Uses Work Coordinate System 6 as the part origin."),
        ["G90"] = new("G90", "Absolute Mode", "Coordinates are measured from the fixed origin (0, 0, 0)."),
        ["G91"] = new("G91", "Relative (Incremental) Mode", "Coordinates are measured as distances from the tool's current position."),

        // Compensation & Drilling Cycles
        ["G40"] = new("G40", "Cancel Cutter Comp", "Turns off cutter radius compensation so the tool center follows the path."),
        ["G41"] = new("G41", "Cutter Comp Left", "Offsets the tool center to the left of the programmed line by the tool radius."),
        ["G42"] = new("G42", "Cutter Comp Right", "Offsets the tool center to the right of the programmed line by the tool radius."),
        ["G43"] = new("G43", "Tool Length Comp", "Applies the stored height offset for the active tool."),
        ["G49"] = new("G49", "Cancel Tool Length", "Turns off tool length offset compensation."),
        ["G80"] = new("G80", "Cancel Canned Cycle", "Stops any active drilling cycle (like G81 or G83) and returns to normal motion."),
        ["G81"] = new("G81", "Simple Drilling Cycle", "Drills straight down to depth Z at the X/Y position, then retracts to R."),
        ["G83"] = new("G83", "Peck Drilling Cycle", "Drills down in small steps (pecks) to clear chips, retracting between pecks."),

        // Machine M-Codes
        ["M00"] = new("M00", "Program Stop", "Pauses the entire program until the operator presses Cycle Start again."),
        ["M01"] = new("M01", "Optional Stop", "Pauses the program only if the Optional Stop switch is turned on."),
        ["M02"] = new("M02", "End of Program", "Marks the end of the program and stops the machine."),
        ["M03"] = new("M03", "Spindle ON (CW)", "Starts the cutting tool spinning clockwise at speed S (RPM)."),
        ["M04"] = new("M04", "Spindle ON (CCW)", "Starts the cutting tool spinning counter-clockwise at speed S (RPM)."),
        ["M05"] = new("M05", "Spindle OFF", "Stops the spindle from spinning."),
        ["M06"] = new("M06", "Tool Change", "Changes to the tool number selected by T."),
        ["M08"] = new("M08", "Coolant ON", "Turns on flood coolant to cool the tool and wash away chips."),
        ["M09"] = new("M09", "Coolant OFF", "Turns off all coolant."),
        ["M30"] = new("M30", "End & Rewind", "Ends the program, stops spindle/coolant, and rewinds back to the first line.")
    };

    public static string NormalizeCode(char letter, double value)
    {
        char upper = char.ToUpperInvariant(letter);
        double rounded = Math.Round(value, 4);
        if (Math.Abs(rounded - Math.Truncate(rounded)) < 0.0001)
        {
            int intVal = (int)Math.Truncate(rounded);
            return $"{upper}{intVal:D2}";
        }

        return $"{upper}{rounded.ToString("0.###", CultureInfo.InvariantCulture)}";
    }

    public static bool TryGetCode(string normalizedCode, out CodeDefinition definition)
    {
        return Codes.TryGetValue(normalizedCode, out definition);
    }

    public static CodeDefinition DescribeWord(char letter, double value, bool isAbsolute, string unitLabel, string feedUnitLabel)
    {
        char upper = char.ToUpperInvariant(letter);
        string numText = value.ToString("0.###", CultureInfo.InvariantCulture);

        return upper switch
        {
            'X' => new($"X{numText}", "X Position", isAbsolute
                ? $"Move to X = {numText} {unitLabel} from the origin (left/right axis)."
                : $"Shift by {FormatSigned(value)} {unitLabel} along X (right is +, left is -)."),
            'Y' => new($"Y{numText}", "Y Position", isAbsolute
                ? $"Move to Y = {numText} {unitLabel} from the origin (front/back axis)."
                : $"Shift by {FormatSigned(value)} {unitLabel} along Y (up is +, down is -)."),
            'Z' => new($"Z{numText}", "Z Height", isAbsolute
                ? (value < 0
                    ? $"Lower tool to Z = {numText} {unitLabel} (below surface — cutting)."
                    : $"Raise/set tool to Z = {numText} {unitLabel} (safe height above or at surface).")
                : $"Shift vertically by {FormatSigned(value)} {unitLabel} along Z."),
            'I' => new($"I{numText}", "Arc Center X Offset", $"Horizontal offset ({FormatSigned(value)} {unitLabel}) from arc start to center."),
            'J' => new($"J{numText}", "Arc Center Y Offset", $"Vertical offset ({FormatSigned(value)} {unitLabel}) from arc start to center."),
            'K' => new($"K{numText}", "Arc Center Z Offset", $"Z offset ({FormatSigned(value)} {unitLabel}) from arc start to center."),
            'R' => new($"R{numText}", "Arc Radius / Retract", $"Radius of {numText} {unitLabel} for arcs (or retract height in G81/G83 drilling cycles)."),
            'F' => new($"F{numText}", "Feed Rate", $"Sets cutting speed to {numText} {feedUnitLabel}."),
            'S' => new($"S{numText}", "Spindle Speed", $"Sets spindle rotation speed to {numText} RPM."),
            'T' => new($"T{numText}", "Tool Number", $"Selects tool #{numText} from the tool magazine."),
            'P' => new($"P{numText}", "Parameter / Dwell", $"Sets pause duration or cycle parameter ({numText})."),
            'Q' => new($"Q{numText}", "Peck Depth", $"Sets step depth per peck ({numText} {unitLabel}) in peck drilling."),
            'N' => new($"N{numText}", "Line Label", $"Optional block/sequence number ({numText}) for human reference."),
            'O' => new($"O{numText}", "Program Number", $"Identifies the CNC program (O{numText})."),
            _ => new($"{upper}{numText}", $"Unknown Word '{upper}'", $"'{upper}' is not a standard word in this study simulator.")
        };
    }

    private static string FormatSigned(double value)
    {
        string abs = Math.Abs(value).ToString("0.###", CultureInfo.InvariantCulture);
        return value >= 0 ? $"+{abs}" : $"-{abs}";
    }
}
