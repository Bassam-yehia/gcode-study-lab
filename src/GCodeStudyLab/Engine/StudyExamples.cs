using GCodeStudyLab.Models;

namespace GCodeStudyLab.Engine;

public static class StudyExamples
{
    public static IReadOnlyList<StudyExample> All { get; } =
    [
        new(
            "1. First Square (G00 & G01)",
            "Rapid approach, Z plunge, straight cuts, retract, end",
            """
            (Lesson 1: Cut a 50 x 40 mm square)
            G21        ; Work in millimeters
            G90        ; Use absolute coordinates from (0, 0)
            G17        ; Select the flat XY plane
            M03 S1200  ; Start spindle clockwise at 1200 RPM
            G00 Z5     ; Lift to safe height
            G00 X10 Y10 ; Rapid travel to bottom-left corner
            G01 Z-2 F150 ; Plunge into material slowly
            G01 X60 Y10 F300 ; Cut bottom edge right
            G01 X60 Y50 ; Cut right edge up
            G01 X10 Y50 ; Cut top edge left
            G01 X10 Y10 ; Cut left edge back to start
            G00 Z5      ; Lift back to safe height
            M05         ; Stop spindle
            M30         ; End program and rewind
            """),

        new(
            "2. Rounded Corners (G02 & G03)",
            "Clockwise and counter-clockwise arcs plus a full circle",
            """
            (Lesson 2: Arcs with G02 CW, G03 CCW, and full circle)
            G21 G90 G17
            M03 S1500
            G00 Z5
            G00 X20 Y10
            G01 Z-1.5 F200
            G01 X50 Y10 F300
            G03 X60 Y20 I0 J10  ; Counter-clockwise corner arc
            G01 X60 Y40
            G03 X50 Y50 I-10 J0 ; Top-right rounded corner
            G01 X20 Y50
            G03 X10 Y40 I0 J-10 ; Top-left rounded corner
            G01 X10 Y20
            G03 X20 Y10 I10 J0  ; Back to bottom-left
            G00 Z5
            G00 X35 Y20         ; Move to bottom of center hole
            G01 Z-1.5 F180
            G02 X35 Y20 I0 J10  ; Full 360 degree clockwise circle
            G00 Z5
            M30
            """),

        new(
            "3. Absolute vs Relative (G90 & G91)",
            "Same stair-step shape drawn in both coordinate modes",
            """
            (Lesson 3: Compare G90 Absolute vs G91 Relative)
            G21 G17
            G90          ; ABSOLUTE: measured from (0, 0)
            G00 Z5
            G00 X0 Y0
            G01 Z-1 F250
            G01 X15 Y0
            G01 X15 Y15
            G01 X30 Y15
            G01 X30 Y30
            G00 Z5
            G00 X45 Y0   ; Jump to start the second shape
            G91          ; RELATIVE: measured from current spot
            G01 Z-6 F250
            G01 X15 Y0   ; Right 15 mm
            G01 X0 Y15   ; Up 15 mm
            G01 X15 Y0   ; Right 15 mm
            G01 X0 Y15   ; Up 15 mm
            G90          ; Always switch back to G90!
            G00 Z5
            M30
            """),

        new(
            "4. Triangle & Z-Depth",
            "Diagonal cuts, feed rate changes, and spindle control",
            """
            (Lesson 4: Triangle cut at two depths)
            G21 G90 G17
            M03 S1800
            G00 Z5
            G00 X10 Y10
            G01 Z-1 F120     ; First shallow pass
            G01 X60 Y10 F350 ; Base edge
            G01 X35 Y53.3    ; Diagonal right edge
            G01 X10 Y10      ; Diagonal left edge
            G01 Z-2 F120     ; Deeper second pass
            G01 X60 Y10 F280
            G01 X35 Y53.3
            G01 X10 Y10
            G00 Z5
            M05
            M30
            """),

        new(
            "5. Drill Pattern (G81)",
            "Bolt-hole pattern with rapid moves and canned drilling",
            """
            (Lesson 5: 4 corner holes + 1 center hole)
            G21 G90 G17
            M03 S2000
            G00 Z10
            G81 X10 Y10 Z-8 R2 F120 ; Bottom-left hole
            X60 Y10                 ; Bottom-right hole
            X60 Y50                 ; Top-right hole
            X10 Y50                 ; Top-left hole
            X35 Y30                 ; Center hole
            G80                     ; Cancel drilling cycle
            G00 Z10
            M05
            M30
            """)
    ];

    public static IReadOnlyList<GlossaryEntry> Glossary { get; } =
    [
        new("G00", "Motion", "Rapid Move", "Moves quickly without cutting to get to the next spot.", "G00 X20 Y15"),
        new("G01", "Motion", "Linear Cut", "Cuts a straight line at the active feed rate (F).", "G01 X60 Y15 F300"),
        new("G02", "Motion", "Clockwise Arc", "Cuts a circular arc going clockwise (CW).", "G02 X30 Y20 I10 J0"),
        new("G03", "Motion", "Counter-Clockwise Arc", "Cuts a circular arc going counter-clockwise (CCW).", "G03 X20 Y30 I0 J10"),
        new("G04", "Motion", "Dwell (Pause)", "Pauses the machine for a duration set by P.", "G04 P1000"),
        new("G28", "Motion", "Return Home", "Moves rapidly back to the home position (0, 0, 0).", "G28"),

        new("G17", "Plane", "XY Plane", "Selects the flat XY plane (standard for 2D/3D milling).", "G17"),
        new("G18", "Plane", "XZ Plane", "Selects the vertical XZ plane.", "G18"),
        new("G19", "Plane", "YZ Plane", "Selects the vertical YZ plane.", "G19"),

        new("G20", "Units", "Inches", "Sets all dimensions and feed rates to inches.", "G20"),
        new("G21", "Units", "Millimeters", "Sets all dimensions and feed rates to millimeters.", "G21"),

        new("G90", "Coords", "Absolute Mode", "Coordinates are measured from the fixed origin (0, 0).", "G90"),
        new("G91", "Coords", "Relative Mode", "Coordinates are offsets from the current tool position.", "G91"),

        new("G54", "Offsets", "Work Offset 1", "Uses part origin #1 for the job.", "G54"),
        new("G40", "Comp", "Cancel Cutter Comp", "Tool center travels directly on the drawn line.", "G40"),
        new("G41", "Comp", "Cutter Comp Left", "Offsets tool to the left side of the path.", "G41"),
        new("G42", "Comp", "Cutter Comp Right", "Offsets tool to the right side of the path.", "G42"),

        new("G80", "Drilling", "Cancel Cycle", "Ends an active drilling cycle like G81 or G83.", "G80"),
        new("G81", "Drilling", "Simple Drill", "Drills down to Z, then retracts to R height.", "G81 X20 Y20 Z-8 R2 F120"),
        new("G83", "Drilling", "Peck Drill", "Drills in small pecks to clear chips cleanly.", "G83 X20 Y20 Z-12 R2 Q3 F100"),

        new("M00", "Machine", "Program Stop", "Pauses until operator clicks Cycle Start.", "M00"),
        new("M03", "Machine", "Spindle ON (CW)", "Starts spindle spinning clockwise at RPM S.", "M03 S1200"),
        new("M04", "Machine", "Spindle ON (CCW)", "Starts spindle spinning counter-clockwise.", "M04 S1200"),
        new("M05", "Machine", "Spindle OFF", "Stops the spindle.", "M05"),
        new("M06", "Machine", "Tool Change", "Changes to tool number T.", "M06 T1"),
        new("M08", "Machine", "Coolant ON", "Turns on flood coolant.", "M08"),
        new("M09", "Machine", "Coolant OFF", "Turns off coolant.", "M09"),
        new("M30", "Machine", "End & Rewind", "Finishes the program and resets to line 1.", "M30"),

        new("I / J", "Arc", "Center Offset", "Distance from arc start point to circle center in X (I) and Y (J).", "G02 X30 Y10 I0 J10"),
        new("R", "Arc", "Arc Radius", "Radius for partial arcs (use I/J for full 360° circles).", "G03 X20 Y20 R10"),
        new("F", "Speed", "Feed Rate", "How fast the tool moves while cutting.", "F300"),
        new("S", "Speed", "Spindle Speed", "How fast the tool spins in RPM.", "S1500")
    ];
}
