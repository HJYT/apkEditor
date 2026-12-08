using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using ICSharpCode.AvalonEdit.Rendering;

namespace ApkEditor.App.Controls;

public partial class SmaliEditor : UserControl
{
    private bool _syncing;
    private readonly List<(int Start, int Length)> _matches = [];
    private int _matchIndex = -1;
    private MatchHighlighter? _highlighter;

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(SmaliEditor),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnTextChanged));

    public static readonly DependencyProperty GoToTokenProperty = DependencyProperty.Register(
        nameof(GoToToken), typeof(string), typeof(SmaliEditor),
        new PropertyMetadata(null, OnGoToChanged));

    public static readonly DependencyProperty WordWrapProperty = DependencyProperty.Register(
        nameof(WordWrap), typeof(bool), typeof(SmaliEditor),
        new PropertyMetadata(false, OnWordWrapChanged));

    public static readonly DependencyProperty SyntaxProperty = DependencyProperty.Register(
        nameof(Syntax), typeof(string), typeof(SmaliEditor),
        new PropertyMetadata("smali", OnSyntaxChanged));

    public static readonly DependencyProperty SearchQueryProperty = DependencyProperty.Register(
        nameof(SearchQuery), typeof(string), typeof(SmaliEditor),
        new PropertyMetadata("", OnSearchQueryChanged));

    public static readonly DependencyProperty MatchCaseProperty = DependencyProperty.Register(
        nameof(MatchCase), typeof(bool), typeof(SmaliEditor),
        new PropertyMetadata(false, OnSearchQueryChanged));

    public static readonly DependencyProperty SearchStatusProperty = DependencyProperty.Register(
        nameof(SearchStatus), typeof(string), typeof(SmaliEditor),
        new PropertyMetadata(""));

    public SmaliEditor()
    {
        InitializeComponent();
        Editor.TextChanged += (_, _) =>
        {
            if (_syncing) return;
            _syncing = true;
            Text = Editor.Text;
            _syncing = false;
            if (!string.IsNullOrEmpty(SearchQuery)) RebuildMatches(jump: false);
        };
        Editor.Options.EnableHyperlinks = false;
        Editor.Options.EnableEmailHyperlinks = false;
        Editor.Options.ConvertTabsToSpaces = true;
        Editor.LineNumbersForeground = (Brush)FindResource("Brush.TextMuted");
        Editor.WordWrap = WordWrap;
        Editor.FontSize = FontSize;
        ApplySyntax();
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == FontSizeProperty && Editor is not null)
            Editor.FontSize = FontSize;
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public string? GoToToken
    {
        get => (string?)GetValue(GoToTokenProperty);
        set => SetValue(GoToTokenProperty, value);
    }

    public bool WordWrap
    {
        get => (bool)GetValue(WordWrapProperty);
        set => SetValue(WordWrapProperty, value);
    }

    public string Syntax
    {
        get => (string)GetValue(SyntaxProperty);
        set => SetValue(SyntaxProperty, value);
    }

    public string SearchQuery
    {
        get => (string)GetValue(SearchQueryProperty);
        set => SetValue(SearchQueryProperty, value);
    }

    public bool MatchCase
    {
        get => (bool)GetValue(MatchCaseProperty);
        set => SetValue(MatchCaseProperty, value);
    }

    public string SearchStatus
    {
        get => (string)GetValue(SearchStatusProperty);
        set => SetValue(SearchStatusProperty, value);
    }

    public void Reveal(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return;
        var text = Editor.Text;
        var idx = text.IndexOf(token, StringComparison.Ordinal);
        if (idx < 0) return;
        var loc = Editor.Document.GetLocation(idx);
        Editor.ScrollTo(loc.Line, loc.Column);
        Editor.Select(idx, token.Length);
    }

    public void FindNext()
    {
        if (_matches.Count == 0)
        {
            RebuildMatches(jump: true);
            return;
        }
        var from = Editor.SelectionStart;
        var idx = _matches.FindIndex(m => m.Start > from);
        if (idx < 0) idx = 0;
        SelectMatch(idx);
    }

    public void FindPrevious()
    {
        if (_matches.Count == 0)
        {
            RebuildMatches(jump: false);
            if (_matches.Count == 0) return;
        }
        var from = Editor.SelectionStart;
        var idx = _matches.FindLastIndex(m => m.Start < from);
        if (idx < 0) idx = _matches.Count - 1;
        SelectMatch(idx);
    }

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not SmaliEditor editor || editor._syncing) return;
        var next = e.NewValue as string ?? "";
        if (editor.Editor.Text == next) return;
        editor._syncing = true;
        editor.Editor.Text = next;
        editor._syncing = false;
        if (!string.IsNullOrEmpty(editor.SearchQuery)) editor.RebuildMatches(jump: false);
    }

    private static void OnGoToChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SmaliEditor editor && e.NewValue is string token) editor.Reveal(token);
    }

    private static void OnWordWrapChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SmaliEditor editor) editor.Editor.WordWrap = e.NewValue is true;
    }

    private static void OnSyntaxChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SmaliEditor editor) editor.ApplySyntax();
    }

    private static void OnSearchQueryChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SmaliEditor editor) editor.RebuildMatches(jump: true);
    }

    private void RebuildMatches(bool jump)
    {
        _matches.Clear();
        _matchIndex = -1;
        var q = SearchQuery ?? "";
        if (q.Length == 0)
        {
            _highlighter?.Set([], -1);
            Editor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);
            SearchStatus = "";
            return;
        }

        EnsureHighlighter();
        var text = Editor.Text ?? "";
        var cmp = MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var from = 0;
        while (from < text.Length)
        {
            var i = text.IndexOf(q, from, cmp);
            if (i < 0) break;
            _matches.Add((i, q.Length));
            from = i + Math.Max(1, q.Length);
        }

        if (_matches.Count == 0)
        {
            _highlighter?.Set([], -1);
            Editor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);
            SearchStatus = "无匹配";
            return;
        }

        var caret = Editor.CaretOffset;
        var idx = _matches.FindIndex(m => m.Start >= caret);
        if (idx < 0) idx = 0;
        _highlighter?.Set(_matches, jump ? idx : _matchIndex);
        Editor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);
        if (jump) SelectMatch(idx);
        else SearchStatus = $"{Math.Max(_matchIndex, 0) + 1} / {_matches.Count}";
    }

    private void SelectMatch(int index)
    {
        if (index < 0 || index >= _matches.Count) return;
        _matchIndex = index;
        var (start, length) = _matches[index];
        if (start + length > Editor.Document.TextLength) return;
        Editor.Select(start, length);
        var loc = Editor.Document.GetLocation(start);
        Editor.ScrollTo(loc.Line, loc.Column);
        SearchStatus = $"{index + 1} / {_matches.Count}";
        _highlighter?.Set(_matches, index);
        Editor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);
    }

    private void EnsureHighlighter()
    {
        if (_highlighter is not null) return;
        var all = new SolidColorBrush(Color.FromArgb(72, 226, 168, 92));
        var current = new SolidColorBrush(Color.FromArgb(150, 226, 168, 92));
        all.Freeze();
        current.Freeze();
        _highlighter = new MatchHighlighter(all, current);
        Editor.TextArea.TextView.BackgroundRenderers.Add(_highlighter);
    }

    private void ApplySyntax()
    {
        var name = Syntax?.Trim();
        var asset = string.Equals(name, "XML", StringComparison.OrdinalIgnoreCase)
            ? "pack://application:,,,/Assets/Xml.xshd"
            : "pack://application:,,,/Assets/Smali.xshd";
        try
        {
            var info = Application.GetResourceStream(new Uri(asset));
            if (info is null) return;
            using var reader = XmlReader.Create(info.Stream);
            Editor.SyntaxHighlighting = HighlightingLoader.Load(reader, HighlightingManager.Instance);
        }
        catch
        {
            try
            {
                var fallback = string.Equals(name, "XML", StringComparison.OrdinalIgnoreCase) ? "XML" : null;
                if (fallback is not null)
                    Editor.SyntaxHighlighting = HighlightingManager.Instance.GetDefinition(fallback);
            }
            catch
            {
                // editor still works without highlighting
            }
        }
    }

    private sealed class MatchHighlighter : IBackgroundRenderer
    {
        private IReadOnlyList<(int Start, int Length)> _all = [];
        private int _current = -1;
        private readonly Brush _allBrush;
        private readonly Brush _currentBrush;

        public MatchHighlighter(Brush all, Brush current)
        {
            _allBrush = all;
            _currentBrush = current;
        }

        public KnownLayer Layer => KnownLayer.Selection;

        public void Set(IReadOnlyList<(int Start, int Length)> all, int current)
        {
            _all = all;
            _current = current;
        }

        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            if (_all.Count == 0 || textView.VisualLines.Count == 0 || textView.Document is null)
                return;
            var viewStart = textView.VisualLines[0].FirstDocumentLine.Offset;
            var last = textView.VisualLines[^1].LastDocumentLine;
            var viewEnd = last.EndOffset;
            for (var i = 0; i < _all.Count; i++)
            {
                var (start, length) = _all[i];
                if (start + length < viewStart || start > viewEnd) continue;
                var seg = new TextSegment { StartOffset = start, Length = length };
                var brush = i == _current ? _currentBrush : _allBrush;
                foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, seg))
                    drawingContext.DrawRoundedRectangle(brush, null, rect, 2, 2);
            }
        }
    }
}
