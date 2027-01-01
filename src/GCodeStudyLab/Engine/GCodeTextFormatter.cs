using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace GCodeStudyLab.Engine;

public static partial class GCodeTextFormatter
{
    private enum TokenKind
    {
        Word,
        LineNumber,
        ProgramId,
        Delimiter,
        ParenComment,
        SemicolonComment,
        Other
    }

    private readonly record struct FormatToken(
        TokenKind Kind,
        int StartIndex,
        int EndIndex,
        char Letter,
        double Value,
        string NormalizedCode);

    private static readonly HashSet<string> MotionOrCycleGCodes = new(StringComparer.Ordinal)
    {
        "G00", "G01", "G02", "G03", "G04", "G28", "G80", "G81", "G83"
    };

    private static readonly HashSet<string> SetupGCodes = new(StringComparer.Ordinal)
    {
        "G17", "G18", "G19", "G20", "G21",
        "G40", "G41", "G42", "G43", "G49",
        "G54", "G55", "G56", "G57", "G58", "G59",
        "G90", "G91"
    };

    private static readonly HashSet<char> AxisLetters = new() { 'X', 'Y', 'Z' };
    private static readonly HashSet<char> ArcOrCoordLetters = new() { 'I', 'J', 'K', 'R' };

    public static string NormalizeLineEndings(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        string normalized = text
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Replace('\u2028', '\n')
            .Replace('\u2029', '\n')
            .Replace('\u0085', '\n')
            .Replace('\v', '\n')
            .Replace('\f', '\n')
            .Replace('\u00A0', ' ');

        return normalized.Replace("\n", "\r\n", StringComparison.Ordinal);
    }

    public static string ChooseBestClipboardText(string? plainText, string? htmlData)
    {
        if (!string.IsNullOrEmpty(plainText) && ContainsLineBreak(plainText))
            return plainText;

        if (string.IsNullOrWhiteSpace(htmlData))
            return plainText ?? string.Empty;

        string extracted = ExtractPlainTextFromHtmlFragment(htmlData);
        if (string.IsNullOrEmpty(extracted))
            return plainText ?? string.Empty;

        int nonEmptyLines = extracted
            .Split('\n')
            .Count(line => !string.IsNullOrWhiteSpace(line));

        if (nonEmptyLines < 2)
            return plainText ?? string.Empty;

        if (string.IsNullOrEmpty(plainText))
            return extracted;

        string plainCompact = StripWhitespace(plainText);
        string htmlCompact = StripWhitespace(extracted);

        return string.Equals(plainCompact, htmlCompact, StringComparison.OrdinalIgnoreCase)
            ? extracted
            : plainText;
    }

    public static string FormatForEditor(string? rawText)
    {
        string normalized = NormalizeLineEndings(rawText);
        if (normalized.Length == 0)
            return string.Empty;

        string[] lines = normalized.Split("\r\n", StringSplitOptions.None);
        var result = new List<string>(lines.Length);

        foreach (string line in lines)
        {
            result.AddRange(SplitFlattenedLine(line));
        }

        return string.Join("\r\n", result);
    }

    private static string ExtractPlainTextFromHtmlFragment(string html)
    {
        string fragment = html;
        const string startMarker = "<!--StartFragment-->";
        const string endMarker = "<!--EndFragment-->";

        int startIdx = html.IndexOf(startMarker, StringComparison.OrdinalIgnoreCase);
        int endIdx = html.IndexOf(endMarker, StringComparison.OrdinalIgnoreCase);

        if (startIdx >= 0 && endIdx > startIdx)
        {
            startIdx += startMarker.Length;
            fragment = html[startIdx..endIdx];
        }
        else
        {
            int bodyIdx = html.IndexOf("<body", StringComparison.OrdinalIgnoreCase);
            if (bodyIdx >= 0)
            {
                fragment = html[bodyIdx..];
            }
            else
            {
                int htmlIdx = html.IndexOf("<html", StringComparison.OrdinalIgnoreCase);
                if (htmlIdx >= 0)
                    fragment = html[htmlIdx..];
            }
        }

        fragment = StyleAndScriptRegex().Replace(fragment, string.Empty);
        fragment = BreakTagRegex().Replace(fragment, "\n");
        fragment = ClosingBlockTagRegex().Replace(fragment, "\n");
        fragment = AnyHtmlTagRegex().Replace(fragment, string.Empty);
        fragment = WebUtility.HtmlDecode(fragment);

        string normalized = fragment
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Replace('\u2028', '\n')
            .Replace('\u2029', '\n')
            .Replace('\u0085', '\n')
            .Replace('\u00A0', ' ');

        string[] lines = normalized.Split('\n');
        int first = 0;
        while (first < lines.Length && string.IsNullOrWhiteSpace(lines[first]))
            first++;

        int last = lines.Length - 1;
        while (last >= first && string.IsNullOrWhiteSpace(lines[last]))
            last--;

        if (first > last)
            return string.Empty;

        return string.Join("\n", lines[first..(last + 1)]);
    }

    private static IReadOnlyList<string> SplitFlattenedLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return [line];

        var tokens = TokenizeLine(line);
        if (tokens.Count <= 1)
            return [line];

        var hardSplits = FindSplitIndices(tokens, allowSoftSplits: false);
        if (hardSplits.Count == 0)
            return [line];

        var splits = FindSplitIndices(tokens, allowSoftSplits: true);
        if (splits.Count == 0)
            return [line];

        var slices = new List<string>(splits.Count + 1);
        int start = 0;

        foreach (int splitIdx in splits)
        {
            string part = line[start..splitIdx].Trim();
            if (part.Length > 0)
                slices.Add(part);
            start = splitIdx;
        }

        string tail = line[start..].Trim();
        if (tail.Length > 0)
            slices.Add(tail);

        return slices.Count > 0 ? slices : [line];
    }

    private static List<int> FindSplitIndices(List<FormatToken> tokens, bool allowSoftSplits)
    {
        var splitOffsets = new List<int>();

        bool hasAnyCode = false;
        bool hasLeadingComment = false;
        bool hasLineNumber = false;
        bool hasProgramId = false;
        bool hasDelimiter = false;
        bool hasMotion = false;
        bool hasCoords = false;
        bool hasSetup = false;
        bool hasMachineM = false;
        bool hasTool = false;
        string lastCode = string.Empty;
        var seenAxes = new HashSet<char>();

        void ResetBlockState()
        {
            hasAnyCode = false;
            hasLeadingComment = false;
            hasLineNumber = false;
            hasProgramId = false;
            hasDelimiter = false;
            hasMotion = false;
            hasCoords = false;
            hasSetup = false;
            hasMachineM = false;
            hasTool = false;
            lastCode = string.Empty;
            seenAxes.Clear();
        }

        foreach (var token in tokens)
        {
            bool shouldSplit = false;
            bool isComment = token.Kind is TokenKind.ParenComment or TokenKind.SemicolonComment;
            bool isMotionOrCycleG = token.Kind == TokenKind.Word && token.Letter == 'G' && MotionOrCycleGCodes.Contains(token.NormalizedCode);
            bool isSetupG = token.Kind == TokenKind.Word && token.Letter == 'G' && SetupGCodes.Contains(token.NormalizedCode);
            bool isMCode = token.Kind == TokenKind.Word && token.Letter == 'M';
            bool isToolWord = token.Kind == TokenKind.Word && token.Letter == 'T';
            bool isAxisWord = token.Kind == TokenKind.Word && AxisLetters.Contains(token.Letter);

            // Hard multi-block boundaries
            if (hasDelimiter)
            {
                shouldSplit = true;
            }
            else if (token.Kind == TokenKind.Delimiter && hasAnyCode)
            {
                shouldSplit = true;
            }
            else if (hasProgramId && !isComment)
            {
                shouldSplit = true;
            }
            else if (token.Kind == TokenKind.LineNumber && hasAnyCode)
            {
                shouldSplit = true;
            }
            else if (isMotionOrCycleG && (hasMotion || hasCoords || hasMachineM))
            {
                shouldSplit = true;
            }
            else if (isAxisWord && seenAxes.Contains(token.Letter))
            {
                shouldSplit = true;
            }
            else if (isMCode && (hasMotion || hasCoords || hasMachineM))
            {
                shouldSplit = true;
            }
            else if (isSetupG && (hasMotion || hasCoords || hasMachineM))
            {
                shouldSplit = true;
            }
            else if (isToolWord && (hasMotion || hasCoords || (hasMachineM && !(lastCode == "M06" && !hasTool))))
            {
                shouldSplit = true;
            }
            else if (allowSoftSplits)
            {
                if (!hasAnyCode && hasLeadingComment && !isComment)
                {
                    shouldSplit = true;
                }
                else if ((isMotionOrCycleG || isMCode) && hasSetup && !hasLineNumber && !hasMotion && !hasCoords && !hasMachineM)
                {
                    shouldSplit = true;
                }
            }

            if (shouldSplit)
            {
                splitOffsets.Add(token.StartIndex);
                ResetBlockState();
            }

            // Record token into current block state
            switch (token.Kind)
            {
                case TokenKind.ParenComment:
                    if (!hasAnyCode)
                        hasLeadingComment = true;
                    break;

                case TokenKind.SemicolonComment:
                    break;

                case TokenKind.Delimiter:
                    hasDelimiter = true;
                    hasAnyCode = true;
                    break;

                case TokenKind.ProgramId:
                    hasProgramId = true;
                    hasAnyCode = true;
                    break;

                case TokenKind.LineNumber:
                    hasLineNumber = true;
                    hasAnyCode = true;
                    break;

                case TokenKind.Other:
                    hasAnyCode = true;
                    break;

                case TokenKind.Word:
                    hasAnyCode = true;
                    if (token.Letter == 'G')
                    {
                        lastCode = token.NormalizedCode;
                        if (MotionOrCycleGCodes.Contains(token.NormalizedCode))
                            hasMotion = true;
                        else if (SetupGCodes.Contains(token.NormalizedCode))
                            hasSetup = true;
                    }
                    else if (token.Letter == 'M')
                    {
                        hasMachineM = true;
                        lastCode = token.NormalizedCode;
                    }
                    else if (AxisLetters.Contains(token.Letter))
                    {
                        hasCoords = true;
                        seenAxes.Add(token.Letter);
                    }
                    else if (ArcOrCoordLetters.Contains(token.Letter))
                    {
                        hasCoords = true;
                    }
                    else if (token.Letter == 'T')
                    {
                        hasTool = true;
                    }
                    break;
            }
        }

        return splitOffsets;
    }

    private static List<FormatToken> TokenizeLine(string line)
    {
        var tokens = new List<FormatToken>();
        int i = 0;

        while (i < line.Length)
        {
            while (i < line.Length && char.IsWhiteSpace(line[i]))
                i++;
            if (i >= line.Length)
                break;

            char c = line[i];

            if (c == ';')
            {
                tokens.Add(new FormatToken(TokenKind.SemicolonComment, i, line.Length, ';', 0, string.Empty));
                break;
            }

            if (c == '(')
            {
                int start = i;
                i++;
                while (i < line.Length && line[i] != ')')
                    i++;
                if (i < line.Length && line[i] == ')')
                    i++;
                tokens.Add(new FormatToken(TokenKind.ParenComment, start, i, '(', 0, string.Empty));
                continue;
            }

            if (c == '%')
            {
                tokens.Add(new FormatToken(TokenKind.Delimiter, i, i + 1, '%', 0, "%"));
                i++;
                continue;
            }

            if (char.IsAsciiLetter(c))
            {
                int start = i;
                char letter = char.ToUpperInvariant(c);
                i++;

                int afterLetter = i;
                while (i < line.Length && char.IsWhiteSpace(line[i]))
                    i++;

                int numStart = i;
                bool hasDigit = false;
                while (i < line.Length && (char.IsDigit(line[i]) || line[i] is '.' or '+' or '-'))
                {
                    if (char.IsDigit(line[i]))
                        hasDigit = true;
                    i++;
                }

                if (hasDigit && double.TryParse(line[numStart..i], NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
                {
                    TokenKind kind = letter switch
                    {
                        'N' => TokenKind.LineNumber,
                        'O' => TokenKind.ProgramId,
                        _ => TokenKind.Word
                    };

                    string norm = letter is 'G' or 'M'
                        ? GCodeDictionary.NormalizeCode(letter, val)
                        : string.Empty;

                    tokens.Add(new FormatToken(kind, start, i, letter, val, norm));
                }
                else
                {
                    i = afterLetter;
                    while (i < line.Length && !char.IsWhiteSpace(line[i]) && line[i] is not ('(' or ';' or '%'))
                        i++;
                    tokens.Add(new FormatToken(TokenKind.Other, start, i, letter, 0, string.Empty));
                }
                continue;
            }

            int otherStart = i;
            while (i < line.Length && !char.IsWhiteSpace(line[i]) && !char.IsAsciiLetter(line[i]) && line[i] is not ('(' or ';' or '%'))
                i++;
            tokens.Add(new FormatToken(TokenKind.Other, otherStart, i, '\0', 0, string.Empty));
        }

        return tokens;
    }

    private static bool ContainsLineBreak(string text)
    {
        foreach (char c in text)
        {
            if (c is '\r' or '\n' or '\u2028' or '\u2029' or '\u0085')
                return true;
        }
        return false;
    }

    private static string StripWhitespace(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (!char.IsWhiteSpace(c) && c != '\u00A0')
                sb.Append(c);
        }
        return sb.ToString();
    }

    [GeneratedRegex(@"<(style|script)\b[^>]*>.*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex StyleAndScriptRegex();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex BreakTagRegex();

    [GeneratedRegex(@"</(?:div|p|li|tr|h[1-6]|pre|blockquote)\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex ClosingBlockTagRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex AnyHtmlTagRegex();
}
