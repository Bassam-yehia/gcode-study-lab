using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GCodeStudyLab.Engine;
using GCodeStudyLab.Models;
using Microsoft.Win32;

namespace GCodeStudyLab;

public partial class MainWindow : Window
{
    private readonly GCodeParser _parser = new();
    private ParseResult _parseResult = new([], [], MachineState.Initial, -10, 60, -10, 50, false);

    private int _activeLineIndex = 0;
    private double _animationProgress = 1.0;
    private bool _isPlaying;
    private double _speedMultiplier = 1.0;
    private double _stepElapsedSeconds;
    private double _stepDurationSeconds = 0.6;
    private DateTime _lastTickUtc;

    private readonly DispatcherTimer _animTimer;
    private bool _suppressEditorEvents;
    private bool _suppressListSync;

    private sealed record TokenRowView(
        string Token,
        string Title,
        string Description,
        Brush BadgeBg,
        Brush BadgeBorder,
        Brush BadgeFg);

    private sealed record AllLineRowView(
        int LineIndex,
        int LineNumber,
        string RawCode,
        string Summary,
        Brush SummaryBrush);

    private static readonly Brush NeutralBg = Freeze(new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9)));
    private static readonly Brush NeutralBorder = Freeze(new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1)));
    private static readonly Brush NeutralFg = Freeze(new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A)));
    private static readonly Brush WarnBg = Freeze(new SolidColorBrush(Color.FromRgb(0xFE, 0xF2, 0xF2)));
    private static readonly Brush WarnBorder = Freeze(new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5)));
    private static readonly Brush WarnFg = Freeze(new SolidColorBrush(Color.FromRgb(0xB9, 0x1C, 0x1C)));
    private static readonly Brush CutBg = Freeze(new SolidColorBrush(Color.FromRgb(0xDB, 0xEA, 0xFE)));
    private static readonly Brush CutFg = Freeze(new SolidColorBrush(Color.FromRgb(0x1D, 0x4E, 0xD8)));
    private static readonly Brush RapidBg = Freeze(new SolidColorBrush(Color.FromRgb(0xFE, 0xF3, 0xC7)));
    private static readonly Brush RapidFg = Freeze(new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09)));
    private static readonly Brush TealBg = Freeze(new SolidColorBrush(Color.FromRgb(0xCC, 0xFB, 0xF1)));
    private static readonly Brush TealFg = Freeze(new SolidColorBrush(Color.FromRgb(0x0F, 0x76, 0x6E)));
    private static readonly Brush NormalSummaryBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55)));
    private static readonly Brush MutedSummaryBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)));

    public MainWindow()
    {
        InitializeComponent();

        DataObject.AddPastingHandler(CodeEditor, CodeEditor_Pasting);

        Gutter.Attach(CodeEditor);
        Gutter.LineClicked += line =>
        {
            StopPlayback();
            MoveCaretToLine(line, focusEditor: true);
        };

        ToolpathView.SegmentClicked += line =>
        {
            StopPlayback();
            MoveCaretToLine(line, focusEditor: false);
        };

        _animTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _animTimer.Tick += AnimTimer_Tick;

        LessonCombo.ItemsSource = StudyExamples.All;
        GlossaryList.ItemsSource = StudyExamples.Glossary;

        // Load Lesson 1 immediately so the app opens with a working live drawing
        LessonCombo.SelectedIndex = 0;
    }

    public void SelectInspectorTab(int index)
    {
        if (index >= 0 && index < InspectorTabs.Items.Count)
            InspectorTabs.SelectedIndex = index;
    }

    public void SelectLineNumber(int oneBasedLine)
    {
        StopPlayback();
        int idx = Math.Clamp(oneBasedLine - 1, 0, Math.Max(0, _parseResult.Lines.Count - 1));
        MoveCaretToLine(idx, focusEditor: false);
        _animationProgress = 1.0;
        RefreshVisualState(showFutureDimmed: true);
    }

    public void FitGraphView() => ToolpathView.FitToBounds();

    private void LessonCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LessonCombo.SelectedItem is not StudyExample example) return;
        StopPlayback();
        LoadCode(example.Code, fitView: true);
    }

    private void LoadCode(string code, bool fitView)
    {
        _suppressEditorEvents = true;
        CodeEditor.Text = GCodeTextFormatter.NormalizeLineEndings(code).TrimEnd();
        _suppressEditorEvents = false;

        Reparse(autoFit: fitView);
        MoveCaretToLine(0, focusEditor: false);
    }

    private void CodeEditor_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        string? plainText = null;
        if (e.DataObject.GetDataPresent(DataFormats.UnicodeText))
            plainText = e.DataObject.GetData(DataFormats.UnicodeText) as string;
        else if (e.DataObject.GetDataPresent(DataFormats.Text))
            plainText = e.DataObject.GetData(DataFormats.Text) as string;

        string? htmlData = e.DataObject.GetDataPresent(DataFormats.Html)
            ? e.DataObject.GetData(DataFormats.Html) as string
            : null;

        if (plainText is null && htmlData is null)
            return;

        string chosen = GCodeTextFormatter.ChooseBestClipboardText(plainText, htmlData);
        string formatted = GCodeTextFormatter.FormatForEditor(chosen);

        e.CancelCommand();
        e.Handled = true;

        using (CodeEditor.DeclareChangeBlock())
        {
            int insertStart = CodeEditor.SelectionStart;
            CodeEditor.SelectedText = formatted;
            CodeEditor.Select(insertStart + formatted.Length, 0);
        }
    }

    private void CodeEditor_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressEditorEvents) return;
        StopPlayback();
        Reparse(autoFit: AutoFitCheck.IsChecked == true);
    }

    private void CodeEditor_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressEditorEvents || _isPlaying) return;
        int caretLine = CodeEditor.GetLineIndexFromCharacterIndex(CodeEditor.CaretIndex);
        if (caretLine < 0) caretLine = 0;
        if (caretLine != _activeLineIndex)
        {
            _activeLineIndex = caretLine;
            _animationProgress = 1.0;
            RefreshVisualState(showFutureDimmed: false);
        }
    }

    private void CodeEditor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Alt)
        {
            if (e.Key == Key.Up)
            {
                StepLine(-1);
                e.Handled = true;
            }
            else if (e.Key == Key.Down)
            {
                StepLine(1);
                e.Handled = true;
            }
        }
    }

    private void Reparse(bool autoFit)
    {
        _parseResult = _parser.Parse(CodeEditor.Text);
        if (_activeLineIndex >= _parseResult.Lines.Count)
            _activeLineIndex = Math.Max(0, _parseResult.Lines.Count - 1);

        var listRows = new List<AllLineRowView>();
        foreach (var line in _parseResult.Lines)
        {
            if (line.Category == LineCategory.Empty) continue;
            Brush brush = line.WarningMessage is not null
                ? WarnFg
                : line.Category == LineCategory.CommentOnly ? MutedSummaryBrush : NormalSummaryBrush;

            listRows.Add(new AllLineRowView(
                line.LineIndex,
                line.LineNumber,
                line.RawText.Trim(),
                line.WarningMessage ?? line.PlainSummary,
                brush));
        }

        _suppressListSync = true;
        AllLinesList.ItemsSource = listRows;
        _suppressListSync = false;

        if (autoFit)
            ToolpathView.FitToBounds();

        RefreshVisualState(showFutureDimmed: _isPlaying);
    }

    private void RefreshVisualState(bool showFutureDimmed)
    {
        Gutter.UpdateState(_parseResult.Lines, _activeLineIndex);
        ToolpathView.SetData(_parseResult, _activeLineIndex, _animationProgress, showFutureDimmed);

        if (_parseResult.Lines.Count == 0 || _activeLineIndex < 0 || _activeLineIndex >= _parseResult.Lines.Count)
        {
            CurrentLineLabel.Text = "Line 1";
            CurrentRawCode.Text = "(empty)";
            CurrentSummaryText.Text = "Type G-code on the left or pick a lesson from the toolbar.";
            WarningBanner.Visibility = Visibility.Collapsed;
            TokenList.ItemsSource = null;
            UpdateStatusStrip(MachineState.Initial);
            return;
        }

        var line = _parseResult.Lines[_activeLineIndex];
        CurrentLineLabel.Text = $"Line {line.LineNumber}";
        CurrentRawCode.Text = string.IsNullOrWhiteSpace(line.RawText) ? "(blank line)" : line.RawText.Trim();
        CurrentSummaryText.Text = line.PlainSummary;

        // Category chip styling
        (string chipText, Brush chipBg, Brush chipFg) = line.Category switch
        {
            LineCategory.Rapid => ("Rapid", RapidBg, RapidFg),
            LineCategory.Cut => ("Cut", CutBg, CutFg),
            LineCategory.Setup => ("Setup", TealBg, TealFg),
            LineCategory.MachineControl => ("Machine", NeutralBg, NeutralFg),
            LineCategory.CommentOnly => ("Note", NeutralBg, MutedSummaryBrush),
            LineCategory.Warning => ("Check", WarnBg, WarnFg),
            _ => ("Blank", NeutralBg, MutedSummaryBrush)
        };
        CategoryChipText.Text = chipText;
        CategoryChip.Background = chipBg;
        CategoryChipText.Foreground = chipFg;

        if (!string.IsNullOrWhiteSpace(line.WarningMessage))
        {
            WarningText.Text = line.WarningMessage;
            WarningBanner.Visibility = Visibility.Visible;
        }
        else
        {
            WarningBanner.Visibility = Visibility.Collapsed;
        }

        var tokenViews = line.Tokens.Select(t => new TokenRowView(
            t.Token,
            t.Title,
            t.Description,
            t.IsWarning ? WarnBg : NeutralBg,
            t.IsWarning ? WarnBorder : NeutralBorder,
            t.IsWarning ? WarnFg : NeutralFg)).ToList();
        TokenList.ItemsSource = tokenViews;

        UpdateStatusStrip(line.StateAfter);
        SyncAllLinesSelection(line.LineIndex);
    }

    private void UpdateStatusStrip(MachineState st)
    {
        StatusX.Text = st.X.ToString("0.00");
        StatusY.Text = st.Y.ToString("0.00");
        StatusZ.Text = st.Z.ToString("0.00");

        if (st.IsCuttingDepth)
        {
            DepthBadge.Background = CutBg;
            DepthBadgeText.Foreground = CutFg;
            DepthBadgeText.Text = "Cutting";
        }
        else
        {
            DepthBadge.Background = NeutralBg;
            DepthBadgeText.Foreground = MutedSummaryBrush;
            DepthBadgeText.Text = "Safe";
        }

        StatusMode.Text = st.IsAbsolute ? "G90 Absolute" : "G91 Relative";
        StatusUnits.Text = st.UnitLabel;
        StatusFeed.Text = $"F{st.FeedRate:0.#} {st.FeedUnitLabel}";
        StatusSpindle.Text = st.SpindleOn
            ? $"Spindle: {st.SpindleDirection} ({st.SpindleRpm:0} RPM)"
            : "Spindle: Off";
        StatusSpindle.Foreground = st.SpindleOn ? TealFg : MutedSummaryBrush;
    }

    private void SyncAllLinesSelection(int lineIndex)
    {
        if (AllLinesList.ItemsSource is not IEnumerable<AllLineRowView> rows) return;
        var match = rows.FirstOrDefault(r => r.LineIndex == lineIndex);
        _suppressListSync = true;
        AllLinesList.SelectedItem = match;
        if (match is not null)
            AllLinesList.ScrollIntoView(match);
        _suppressListSync = false;
    }

    private void MoveCaretToLine(int lineIndex, bool focusEditor)
    {
        int maxLines = Math.Max(CodeEditor.LineCount, _parseResult.Lines.Count);
        if (maxLines <= 0)
        {
            _activeLineIndex = 0;
            _animationProgress = 1.0;
            RefreshVisualState(showFutureDimmed: _isPlaying);
            return;
        }

        int clamped = Math.Clamp(lineIndex, 0, maxLines - 1);
        _activeLineIndex = clamped;
        _animationProgress = 1.0;

        if (CodeEditor.LineCount > clamped)
        {
            int charIndex = CodeEditor.GetCharacterIndexFromLineIndex(clamped);
            if (charIndex >= 0)
            {
                _suppressEditorEvents = true;
                CodeEditor.Select(charIndex, 0);
                CodeEditor.ScrollToLine(clamped);
                _suppressEditorEvents = false;
            }
        }

        if (focusEditor)
            CodeEditor.Focus();

        RefreshVisualState(showFutureDimmed: _isPlaying);
    }

    private void PlayPauseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isPlaying)
        {
            StopPlayback();
            return;
        }

        if (_parseResult.Lines.Count == 0)
            return;

        // If already at the end, restart from line 0
        if (_activeLineIndex >= _parseResult.Lines.Count - 1)
            _activeLineIndex = 0;

        _isPlaying = true;
        PlayPauseButton.Content = "Pause";
        PrepareStepDuration(_activeLineIndex);
        _stepElapsedSeconds = 0;
        _animationProgress = 0;
        _lastTickUtc = DateTime.UtcNow;
        RefreshVisualState(showFutureDimmed: true);
        _animTimer.Start();
    }

    private void StopPlayback()
    {
        if (!_isPlaying) return;
        _isPlaying = false;
        _animTimer.Stop();
        PlayPauseButton.Content = "Play";
        _animationProgress = 1.0;
        RefreshVisualState(showFutureDimmed: false);
    }

    private void AnimTimer_Tick(object? sender, EventArgs e)
    {
        var now = DateTime.UtcNow;
        double dt = Math.Min(0.1, (now - _lastTickUtc).TotalSeconds);
        _lastTickUtc = now;

        _stepElapsedSeconds += dt * _speedMultiplier;
        double progress = _stepDurationSeconds > 0.01 ? _stepElapsedSeconds / _stepDurationSeconds : 1.0;

        if (progress < 1.0)
        {
            _animationProgress = progress;
            ToolpathView.SetData(_parseResult, _activeLineIndex, _animationProgress, showFutureDimmed: true);
            return;
        }

        // Move to next non-empty line
        int next = _activeLineIndex + 1;
        while (next < _parseResult.Lines.Count && _parseResult.Lines[next].Category == LineCategory.Empty)
            next++;

        if (next >= _parseResult.Lines.Count)
        {
            StopPlayback();
            return;
        }

        _activeLineIndex = next;
        _stepElapsedSeconds = 0;
        _animationProgress = 0;
        PrepareStepDuration(_activeLineIndex);

        if (CodeEditor.LineCount > _activeLineIndex)
        {
            int charIdx = CodeEditor.GetCharacterIndexFromLineIndex(_activeLineIndex);
            if (charIdx >= 0)
            {
                _suppressEditorEvents = true;
                CodeEditor.Select(charIdx, 0);
                CodeEditor.ScrollToLine(_activeLineIndex);
                _suppressEditorEvents = false;
            }
        }

        RefreshVisualState(showFutureDimmed: true);
    }

    private void PrepareStepDuration(int lineIndex)
    {
        if (lineIndex < 0 || lineIndex >= _parseResult.Lines.Count)
        {
            _stepDurationSeconds = 0.4;
            return;
        }

        var line = _parseResult.Lines[lineIndex];
        if (line.Segment is { } seg)
        {
            if (seg.Kind == SegmentKind.Drill)
                _stepDurationSeconds = 0.65;
            else
                _stepDurationSeconds = Math.Clamp(0.45 + seg.Length * 0.012, 0.45, 1.35);
        }
        else if (line.Category == LineCategory.Empty)
        {
            _stepDurationSeconds = 0.05;
        }
        else
        {
            _stepDurationSeconds = 0.55;
        }
    }

    private void PrevButton_Click(object sender, RoutedEventArgs e) => StepLine(-1);
    private void NextButton_Click(object sender, RoutedEventArgs e) => StepLine(1);

    private void StepLine(int delta)
    {
        StopPlayback();
        int target = Math.Clamp(_activeLineIndex + delta, 0, Math.Max(0, _parseResult.Lines.Count - 1));
        MoveCaretToLine(target, focusEditor: false);
        RefreshVisualState(showFutureDimmed: true);
    }

    private void SpeedCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SpeedCombo.SelectedItem is ComboBoxItem item &&
            item.Tag is string tag &&
            double.TryParse(tag, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double speed))
        {
            _speedMultiplier = speed;
        }
    }

    private void FitViewButton_Click(object sender, RoutedEventArgs e) => ToolpathView.FitToBounds();

    private void OpenButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Open G-Code File",
            Filter = "G-Code files (*.nc;*.gcode;*.ngc;*.tap;*.txt)|*.nc;*.gcode;*.ngc;*.tap;*.txt|All files (*.*)|*.*"
        };

        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                string content = File.ReadAllText(dlg.FileName);
                StopPlayback();
                LessonCombo.SelectedIndex = -1;
                LoadCode(GCodeTextFormatter.FormatForEditor(content), fitView: true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not open file:\n{ex.Message}", "Open Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Save G-Code File",
            Filter = "G-Code file (*.nc)|*.nc|G-Code file (*.gcode)|*.gcode|Text file (*.txt)|*.txt",
            DefaultExt = ".nc",
            FileName = "study-program.nc"
        };

        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                File.WriteAllText(dlg.FileName, CodeEditor.Text);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not save file:\n{ex.Message}", "Save Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        StopPlayback();
        LessonCombo.SelectedIndex = -1;
        _suppressEditorEvents = true;
        CodeEditor.Clear();
        _suppressEditorEvents = false;
        _activeLineIndex = 0;
        Reparse(autoFit: true);
        CodeEditor.Focus();
    }

    private void QuickInsert_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string snippet })
            InsertSnippetLine(snippet);
    }

    private void InsertSnippetLine(string snippet)
    {
        StopPlayback();
        string current = CodeEditor.Text;
        string prefix = string.IsNullOrEmpty(current) || current.EndsWith('\n') ? string.Empty : "\r\n";
        string updated = current + prefix + snippet;

        _suppressEditorEvents = true;
        CodeEditor.Text = updated;
        _suppressEditorEvents = false;

        int maxLines = Math.Max(CodeEditor.LineCount, 1);
        int lastLine = Math.Max(0, maxLines - 1);
        _activeLineIndex = lastLine;
        Reparse(autoFit: AutoFitCheck.IsChecked == true);
        MoveCaretToLine(Math.Max(0, _parseResult.Lines.Count - 1), focusEditor: true);
    }

    private void AllLinesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressListSync) return;
        if (AllLinesList.SelectedItem is AllLineRowView row)
        {
            StopPlayback();
            MoveCaretToLine(row.LineIndex, focusEditor: false);
            RefreshVisualState(showFutureDimmed: true);
        }
    }

    private void GlossaryFilterBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        string query = GlossaryFilterBox.Text.Trim();
        if (string.IsNullOrEmpty(query))
        {
            GlossaryList.ItemsSource = StudyExamples.Glossary;
            return;
        }

        GlossaryList.ItemsSource = StudyExamples.Glossary
            .Where(g =>
                g.Code.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                g.Category.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                g.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                g.Explanation.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private void GlossaryList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (GlossaryList.SelectedItem is GlossaryEntry entry)
            InsertSnippetLine(entry.Example);
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        if (freezable.CanFreeze) freezable.Freeze();
        return freezable;
    }
}
