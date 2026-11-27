using System.Diagnostics;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Path = Avalonia.Controls.Shapes.Path;

namespace BradleysApps;

/// <summary>The colors: Cadence's dark palette and its rose accent.</summary>
static class Ink
{
    public static IBrush Of(string hex) => new SolidColorBrush(Color.Parse(hex));
    public static readonly IBrush Canvas = Of("#0F0F11");
    public static readonly IBrush Title = Of("#F4F1F6");
    public static readonly IBrush Soft = Of("#A09CA8");
    public static readonly IBrush Meta = Of("#8B8794");
    public static readonly IBrush Accent = Of("#C38A9B");
    public static readonly IBrush Link = Of("#D9A3BB");
    public static readonly IBrush Green = Of("#86D3A3");
    public static readonly IBrush Red = Of("#EC8E8E");
    public static readonly IBrush Amber = Of("#E3C08A");
    public static readonly IBrush Rule = Of("#26262C");
    public static readonly FontFamily Font = new("Segoe UI Variable Display, Segoe UI");
    public static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
}

/// <summary>Cadence: its picture, name, line, the line under it while it works, its links, and a check when it is done.</summary>
sealed class Card : Border, IReport
{
    /// <summary>The copy on this PC was found damaged: the end says "Repaired".</summary>
    public bool Damaged;

    readonly Image picture = new() { Width = 46, Height = 46, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock left = new() { FontSize = 12.5, Foreground = Ink.Meta, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel links = new() { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock right = new() { FontSize = 12.5, Foreground = Ink.Soft, VerticalAlignment = VerticalAlignment.Center };
    readonly Panel info = new();
    readonly Path check;
    readonly Border track, fill, head, glider;
    readonly Panel line;
    CancellationTokenSource? gliding;
    double fraction = -1;

    public Card()
    {
        CornerRadius = new CornerRadius(14);
        BorderThickness = new Thickness(1);
        BorderBrush = Ink.Rule;
        Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.Parse("#19191D"), 0), new GradientStop(Color.Parse("#151518"), 1) },
        };
        ClipToBounds = true;
        Margin = new Thickness(0, 0, 0, 12);

        try { picture.Source = new Bitmap(AssetLoader.Open(new Uri("avares://CadenceInstaller/Assets/cadence.png"))); } catch { }

        var name = new TextBlock { Text = Cadence.Name, FontSize = 18, Foreground = Ink.Title, FontFamily = Ink.Font };
        var about = new TextBlock { Text = Cadence.Description, FontSize = 13, Foreground = Ink.Soft, TextWrapping = TextWrapping.Wrap, LineHeight = 18.5, Margin = new Thickness(0, 3, 0, 0) };
        var row = new DockPanel { Margin = new Thickness(0, 7, 0, 0), LastChildFill = true };
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(right);
        var leftRow = new WrapPanel { Orientation = Orientation.Horizontal };
        leftRow.Children.Add(left);
        leftRow.Children.Add(links);
        row.Children.Add(leftRow);
        info.Children.Add(row);
        info.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(220) }];
        left.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(220) }];
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 16, 0) };
        text.Children.Add(name);
        text.Children.Add(about);
        text.Children.Add(info);

        // the green check that draws itself in once Cadence is installed
        check = new Path
        {
            Data = Geometry.Parse("M5,11.5 L9,15.5 L17.5,6"), Stroke = Ink.Green, StrokeThickness = 2.4,
            StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center,
            StrokeDashArray = new AvaloniaList<double> { 10, 10 }, StrokeDashOffset = 10, Opacity = 0, // hidden, but its room kept: the text never reflows
            Transitions = [new DoubleTransition { Property = Shape.StrokeDashOffsetProperty, Duration = TimeSpan.FromMilliseconds(300), Easing = new CubicEaseOut() }],
        };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(18, 16, 20, 18) };
        Grid.SetColumn(text, 1); Grid.SetColumn(check, 2);
        grid.Children.Add(picture); grid.Children.Add(text); grid.Children.Add(check);

        // the thin line along the bottom edge: fills as bytes arrive, with a lit head; glides while there is no measure
        track = new Border { Background = Ink.Of("#0AFFFFFF") };
        head = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Ink.Of("#F3D4E1"), BoxShadow = BoxShadows.Parse("0 0 10 3 #B3D9A3BB"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -3, -4, -3) };
        var fillPanel = new Panel(); fillPanel.Children.Add(head);
        fill = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left, Width = 0, Child = fillPanel,
            Background = Gradient("#59C38A9B", "#D9A3BB"),
            Transitions = [new DoubleTransition { Property = WidthProperty, Duration = TimeSpan.FromMilliseconds(180) }],
        };
        glider = new Border { Width = 150, HorizontalAlignment = HorizontalAlignment.Left, IsVisible = false, Background = Gradient("#00D9A3BB", "#D9A3BB", "#00D9A3BB") };
        line = new Panel { Height = 2, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0, ClipToBounds = false };
        line.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(200) }];
        line.Children.Add(track); line.Children.Add(fill); line.Children.Add(glider);

        var root = new Panel();
        root.Children.Add(grid);
        root.Children.Add(line);
        Child = root;
    }

    static LinearGradientBrush Gradient(params string[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative) };
        for (var i = 0; i < stops.Length; i++) b.GradientStops.Add(new GradientStop(Color.Parse(stops[i]), stops.Length == 1 ? 0 : (double)i / (stops.Length - 1)));
        return b;
    }

    // ---------------------------------------------------------------- the info line

    public void Say(string words, IBrush? color = null, string rightWords = "", params (string Word, Action Act)[] actions)
    {
        left.Text = words;
        left.Foreground = color ?? Ink.Meta;
        right.Text = rightWords;
        links.Children.Clear();
        foreach (var (word, act) in actions)
        {
            var t = new TextBlock { Text = word, Foreground = Ink.Link, FontSize = 12.5, Cursor = new Cursor(StandardCursorType.Hand) };
            t.PointerEntered += (_, _) => t.TextDecorations = TextDecorations.Underline;
            t.PointerExited += (_, _) => t.TextDecorations = null;
            t.PointerReleased += (_, e) => { e.Handled = true; act(); };
            links.Children.Add(t);
        }
        links.IsVisible = actions.Length > 0;
    }

    public void FadeInInfo() { left.Opacity = 0; Dispatcher.UIThread.Post(() => left.Opacity = 1, DispatcherPriority.Background); }

    // ---------------------------------------------------------------- IReport (called from any thread)

    long lastHave = -1;
    public void Downloading(long have, long? total) => Dispatcher.UIThread.Post(() =>
    {
        if (have == lastHave) return;
        lastHave = have;
        StopGliding();
        line.Opacity = 1;
        fill.Background = Gradient("#59C38A9B", "#D9A3BB");
        head.IsVisible = true;
        if (total is > 0 and var t)
        {
            SetFraction((double)have / t);
            Say("Downloading", Ink.Soft, $"{Mb(have)} of {Mb(t)} MB");
        }
        else Say("Downloading", Ink.Soft, $"{Mb(have)} MB");
    });

    public void Step(string words) => Dispatcher.UIThread.Post(() =>
    {
        Tag = words == "Installing" ? "installing" : "working";
        lastHave = -1;
        Say(words, Ink.Soft);
        line.Opacity = 1;
        fill.Width = 0; fraction = -1;
        StartGliding();
    });

    static string Mb(long bytes) => Math.Max(bytes / 1048576.0, 0).ToString(bytes < 10 * 1048576 ? "0.0" : "0");

    void SetFraction(double f)
    {
        fraction = Math.Clamp(f, 0, 1);
        var w = line.Bounds.Width > 0 ? line.Bounds.Width : Bounds.Width;
        fill.Width = w * fraction;
    }

    void StartGliding()
    {
        if (gliding != null) return;
        gliding = new CancellationTokenSource();
        glider.IsVisible = true;
        var w = Math.Max(line.Bounds.Width, 400);
        var anim = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(1300), IterationCount = IterationCount.Infinite, Easing = new SineEaseInOut(),
            Children =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter(MarginProperty, new Thickness(-150, 0, 0, 0)) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter(MarginProperty, new Thickness(w, 0, 0, 0)) } },
            },
        };
        _ = anim.RunAsync(glider, gliding.Token);
    }

    void StopGliding()
    {
        gliding?.Cancel();
        gliding = null;
        glider.IsVisible = false;
    }

    // ---------------------------------------------------------------- endings

    public void Done(string words, params (string, Action)[] actions)
    {
        Tag = "done";
        StopGliding();
        line.Opacity = 0;
        Say(words, Ink.Green, "", actions);
        check.Opacity = 1;
        Dispatcher.UIThread.Post(() => check.StrokeDashOffset = 0, DispatcherPriority.Background);
    }

    public void Failed(string words, bool amber, params (string, Action)[] actions)
    {
        Tag = "failed";
        StopGliding();
        if (amber || fraction < 0) line.Opacity = 0;
        else
        {
            fill.Background = Gradient("#4DEC8E8E", "#EC8E8E");
            head.IsVisible = false;
        }
        Say(words, amber ? Ink.Amber : Ink.Red, "", actions);
    }

    /// <summary>Back to how it looked before Install (for "Try again").</summary>
    public void Reset()
    {
        Tag = null;
        StopGliding();
        line.Opacity = 0; fill.Width = 0; fraction = -1; lastHave = -1;
        check.Opacity = 0; check.StrokeDashOffset = 10;
    }
}

public sealed class MainWindow : Window
{
    readonly Cadence app = new();
    readonly Card card = new();
    readonly TextBlock heading = new() { FontSize = 36, FontWeight = FontWeight.Light, Foreground = Ink.Title, FontFamily = Ink.Font, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 6) };
    readonly TextBlock sub = new() { FontSize = 14, Foreground = Ink.Soft, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 24), TextAlignment = TextAlignment.Center };
    /// <summary>The line about the old Music Tool, under the card: shown only when it is on this PC.</summary>
    readonly TextBlock notice = new() { FontSize = 12.5, Foreground = Ink.Soft, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 480 };
    readonly TextBlock noticeLink = new() { FontSize = 12.5, Foreground = Ink.Link, Cursor = new Cursor(StandardCursorType.Hand), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0), IsVisible = false };
    readonly StackPanel noticeRow = new() { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 4), IsVisible = false };
    Action? noticeAct;
    /// <summary>Where the old Music Tool is looked for and removed: this PC, or a made-up one in a test run (never both).</summary>
    ToolPlace? place;
    bool toolHere, removing;
    /// <summary>The checkbox for removing the old Music Tool: ticked to start with, shown only when it is here.</summary>
    readonly Border choice, box;
    readonly Path tick;
    bool removeChosen = true;
    readonly Border button;
    readonly TextBlock buttonWord = new() { FontSize = 21, FontFamily = Ink.Font, HorizontalAlignment = HorizontalAlignment.Center };
    readonly Border buttonShine;
    readonly StackPanel foot = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 12, Margin = new Thickness(0, 12, 0, 0), Height = 18 };
    readonly CancellationTokenSource closing = new();
    readonly string work;
    readonly bool testRun = Options.TestFolder != null;
    enum Stage { Ready, Working, Finished }
    Stage stage = Stage.Ready;
    Action? primary;

    static readonly IBrush ButtonOn = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#B97E90"), 0), new GradientStop(Color.Parse("#9B6276"), 1) },
    };

    public MainWindow()
    {
        Title = "Cadence Installer";
        Width = 600;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowDecorations = WindowDecorations.BorderOnly;
        ExtendClientAreaToDecorationsHint = true;
        Background = Ink.Canvas;
        FontFamily = Ink.TextFont;
        RequestedThemeVariant = ThemeVariant.Dark;
        try { Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://CadenceInstaller/Assets/chooser.ico"))); } catch { }

        work = Options.TestFolder ?? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CadenceInstaller", Environment.ProcessId.ToString());

        // the soft rose light at the top
        var glow = new Border
        {
            Height = 300, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
            Background = new RadialGradientBrush
            {
                Center = new RelativePoint(0.5, -0.25, RelativeUnit.Relative), GradientOrigin = new RelativePoint(0.5, -0.25, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(0.55, RelativeUnit.Relative), RadiusY = new RelativeScalar(0.95, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#36C38A9B"), 0), new GradientStop(Color.Parse("#00C38A9B"), 1) },
            },
        };

        // the bar: drag anywhere on it; minimize and close at the right
        var bar = new DockPanel { Height = 36, Background = Brushes.Transparent, LastChildFill = false };
        var close = Glyph("M0,0 L10,10 M10,0 L0,10", () => Close(), Ink.Of("#3A1E24"));
        var minimize = Glyph("M0,5 L10,5", () => WindowState = WindowState.Minimized, Ink.Of("#1E1D22"));
        DockPanel.SetDock(close, Dock.Right); DockPanel.SetDock(minimize, Dock.Right);
        bar.Children.Add(close); bar.Children.Add(minimize);
        bar.PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.Source == bar) BeginMoveDrag(e); };

        buttonShine = new Border { CornerRadius = new CornerRadius(10), Background = Brushes.White, Opacity = 0, IsHitTestVisible = false };
        buttonShine.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(120) }];
        var face = new Panel(); face.Children.Add(buttonShine); face.Children.Add(new Border { Padding = new Thickness(60, 9, 60, 11), Child = buttonWord });
        button = new Border
        {
            CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0), Child = face,
            Cursor = new Cursor(StandardCursorType.Hand), RenderTransform = TransformOperations.Parse("scale(1)"),
            Transitions =
            [
                new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(90) },
                new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(180) },
            ],
        };
        button.PointerEntered += (_, _) => { if (primary != null) buttonShine.Opacity = 0.07; };
        button.PointerExited += (_, _) => { buttonShine.Opacity = 0; button.RenderTransform = TransformOperations.Parse("scale(1)"); };
        button.PointerPressed += (_, _) => { if (primary != null) button.RenderTransform = TransformOperations.Parse("scale(0.97)"); };
        button.PointerReleased += (_, e) =>
        {
            button.RenderTransform = TransformOperations.Parse("scale(1)");
            if (e.InitialPressMouseButton == MouseButton.Left && button.IsPointerOver) primary?.Invoke();
        };

        var body = new StackPanel { Margin = new Thickness(44, 0, 44, 26) };
        heading.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(120) }];
        sub.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(120) }];
        body.Children.Add(heading); body.Children.Add(sub);
        body.Children.Add(card);
        noticeRow.Children.Add(notice); noticeRow.Children.Add(noticeLink);
        noticeLink.PointerEntered += (_, _) => noticeLink.TextDecorations = TextDecorations.Underline;
        noticeLink.PointerExited += (_, _) => noticeLink.TextDecorations = null;
        noticeLink.PointerReleased += (_, _) => noticeAct?.Invoke();
        body.Children.Add(noticeRow);
        tick = new Path { Data = Geometry.Parse("M3.5,8.2 L6.6,11.2 L12.5,4.8"), Stroke = Ink.Canvas, StrokeThickness = 2, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, Width = 16, Height = 16 };
        box = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1.5), Child = tick, VerticalAlignment = VerticalAlignment.Center };
        var choiceRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9 };
        choiceRow.Children.Add(box);
        choiceRow.Children.Add(new TextBlock { Text = OldMusicTool.Choice, FontSize = 13, Foreground = Ink.Soft, VerticalAlignment = VerticalAlignment.Center });
        choice = new Border { Child = choiceRow, Background = Brushes.Transparent, Padding = new Thickness(6, 4), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 2), Cursor = new Cursor(StandardCursorType.Hand), Focusable = true, IsVisible = false };
        choice.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == MouseButton.Left) SetChoice(!removeChosen); };
        choice.KeyDown += (_, e) => { if (e.Key == Key.Space) { SetChoice(!removeChosen); e.Handled = true; } };
        body.Children.Insert(body.Children.IndexOf(noticeRow), choice);
        SetChoice(true);
        body.Children.Add(button);
        body.Children.Add(foot);

        var layout = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        layout.Children.Add(bar); layout.Children.Add(body);
        var root = new Panel();
        root.Children.Add(glow); root.Children.Add(layout);
        Content = root;

        heading.Text = "Get Cadence";
        sub.Text = "One click, and it keeps itself up to date.";
        card.Say("Looking for the newest version");

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && primary != null) { primary(); e.Handled = true; }
            else if (e.Key == Key.Escape && stage != Stage.Working) Close();
        };
        Closing += OnClosing;
        Opened += async (_, _) =>
        {
            if (Options.ShotState != null) { await Shot.Take(this, card, Options.ShotState, Options.ShotFile!); return; }
            await Start();
            // --auto (only with --test-run): presses Install once the newest version is known, for an unattended test
            if (testRun && Environment.GetCommandLineArgs().Contains("--auto")) { await Task.Delay(600); Install(); }
        };
        Refresh();
    }

    Border Glyph(string data, Action act, IBrush hover)
    {
        var path = new Path { Data = Geometry.Parse(data), Stroke = Ink.Of("#6B6873"), StrokeThickness = 1.2, Width = 10, Height = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var b = new Border { Width = 46, Height = 36, Background = Brushes.Transparent, Child = path };
        b.Transitions = [new BrushTransition { Property = Border.BackgroundProperty, Duration = TimeSpan.FromMilliseconds(100) }];
        b.PointerEntered += (_, _) => { b.Background = hover; path.Stroke = Ink.Title; };
        b.PointerExited += (_, _) => { b.Background = Brushes.Transparent; path.Stroke = Ink.Of("#6B6873"); };
        b.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == MouseButton.Left && b.IsPointerOver) act(); };
        return b;
    }

    // ---------------------------------------------------------------- the words at the top, the button, the lines under it

    public void SetHeading(string h, string s)
    {
        if (heading.Text == h && sub.Text == s) return;
        heading.Opacity = 0; sub.Opacity = 0;
        DispatcherTimer.RunOnce(() => { heading.Text = h; sub.Text = s; heading.Opacity = 1; sub.Opacity = 1; }, TimeSpan.FromMilliseconds(120));
    }

    /// <summary>Ticks or unticks the box (only before Install is pressed).</summary>
    public void SetChoice(bool on)
    {
        if (stage != Stage.Ready) return;
        removeChosen = on;
        tick.IsVisible = on;
        box.Background = on ? Ink.Accent : Brushes.Transparent;
        box.BorderBrush = on ? Ink.Accent : Ink.Meta;
    }

    /// <summary>Shows the checkbox (the Music Tool is here) or hides it.</summary>
    public void ShowChoice(bool on) => choice.IsVisible = on;

    /// <summary>The line about the old Music Tool (null hides it), with one link under it when there is something to do.</summary>
    public void SayNotice(string? words, IBrush? color = null, string? link = null, Action? act = null)
    {
        noticeRow.IsVisible = words != null;
        notice.Text = words ?? "";
        notice.Foreground = color ?? Ink.Soft;
        noticeLink.Text = link ?? "";
        noticeLink.IsVisible = link != null;
        noticeAct = act;
    }

    /// <summary>The one loud word: <paramref name="act"/> null shows it dimmed; <paramref name="quiet"/> shows a plain word.</summary>
    public void SetButton(string? word, Action? act, bool quiet = false)
    {
        button.Opacity = word != null ? 1 : 0;
        button.IsHitTestVisible = word != null;
        buttonWord.Text = word ?? "";
        primary = act;
        var loud = act != null && !quiet;
        button.Background = loud ? ButtonOn : quiet ? Brushes.Transparent : Ink.Of("#26242A");
        button.BoxShadow = loud ? BoxShadows.Parse("0 6 22 0 #47C38A9B") : default;
        buttonWord.Foreground = loud ? Ink.Of("#FFF6FA") : quiet ? Ink.Soft : Ink.Of("#8D8794");
        buttonWord.FontSize = quiet ? 17 : 21;
        button.Cursor = new Cursor(act != null ? StandardCursorType.Hand : StandardCursorType.Arrow);
    }

    public void SetFoot(string words, params (string Word, Action Act)[] actions)
    {
        foot.Children.Clear();
        foot.Children.Add(new TextBlock { Text = words, FontSize = 12, Foreground = Ink.Meta });
        foreach (var (word, act) in actions)
        {
            var t = new TextBlock { Text = word, FontSize = 12, Foreground = Ink.Link, Cursor = new Cursor(StandardCursorType.Hand) };
            t.PointerEntered += (_, _) => t.TextDecorations = TextDecorations.Underline;
            t.PointerExited += (_, _) => t.TextDecorations = null;
            t.PointerReleased += (_, _) => act();
            foot.Children.Add(t);
        }
    }

    void Refresh()
    {
        if (stage != Stage.Ready) return;
        SetButton("Install", Install);
        if (testRun) SetFoot("Test run: downloads and checks only, installs nothing.");
        else if (app.Here != null && !card.Damaged) SetFoot("Install puts the newest version over the one here.");
        else SetFoot("No admin rights needed.");
    }

    // ---------------------------------------------------------------- what happens

    async Task Start()
    {
        CleanOldWork();
        toolHere = await Task.Run(() =>
        {
            app.Look();
            place = testRun ? PretendPc() : ToolPlace.ThisPc();
            return OldMusicTool.Here(place);
        });
        ShowChoice(toolHere);
        Refresh();
        await Describe();
    }

    /// <summary>
    /// A test run's made-up PC, in the test folder: an old Music Tool with its shortcuts and task, unless --no-tool;
    /// --tool-running makes it count as open (delete the file "music-tool-is-running" there to close it).
    /// </summary>
    ToolPlace PretendPc()
    {
        var args = Environment.GetCommandLineArgs();
        var root = System.IO.Path.Combine(work, "pretend-pc");
        if (args.Contains("--no-tool")) { if (Directory.Exists(root)) Directory.Delete(root, true); return ToolPlace.Pretend(root); }
        var p = ToolPlace.MakePretend(root);
        if (args.Contains("--tool-running")) File.WriteAllText(System.IO.Path.Combine(root, "music-tool-is-running"), "");
        return p;
    }

    /// <summary>The line under Cadence's description once the newest release is known.</summary>
    async Task Describe()
    {
        try
        {
            var r = await app.Newest(closing.Token);
            if (stage != Stage.Ready) return;
            if (app.Here is { } h)
            {
                var damage = await Task.Run(app.Damage);
                if (stage != Stage.Ready) return;
                card.Damaged = damage != null;
                // something wrong with it: Install puts it right (settings and library stay as they are)
                if (damage != null) card.Say($"On this PC, but {damage}. Install repairs it.", Ink.Amber);
                else card.Say(h.Version == null ? "On this PC. It keeps itself up to date."
                    : Releases.Compare(h.Version, r.Version) >= 0 ? $"On this PC, version {h.Version}, the newest."
                    : $"On this PC, version {h.Version}. It will update itself to {r.Version}.");
                Refresh();
            }
            else
            {
                var size = r.Find(n => n.EndsWith("Setup.exe", StringComparison.OrdinalIgnoreCase))?.Size;
                card.Say($"Version {r.Version}{(size is > 0 and var s ? $", {Math.Max(1, Math.Round(s / 1048576.0)):0} MB" : "")}");
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            if (stage != Stage.Ready) return;
            card.Say(e is Problem ? e.Message : "Couldn't reach GitHub. Check your internet connection.", Ink.Red, "", ("Try again", () => { card.Say("Looking for the newest version"); _ = Describe(); }));
        }
        catch (OperationCanceledException) { return; }
        card.FadeInInfo();
    }

    async void Install()
    {
        if (stage != Stage.Ready || primary == null) return;
        primary = null;
        // an open Cadence is named before anything starts, so nothing is left half done (an open Music Tool never
        // holds Cadence up: its removal waits until after, with Try again)
        var open = await Task.Run(() => { app.Look(); return app.IsRunning(); });
        if (open && !testRun) { card.Say("Close Cadence first, then click Install.", Ink.Amber); Refresh(); return; }
        _ = Run();
    }

    async Task Run()
    {
        stage = Stage.Working;
        choice.Opacity = 0.6; choice.Cursor = new Cursor(StandardCursorType.Arrow);
        SetHeading("Installing", "You can keep using your PC. This takes about a minute.");
        SetButton(null, null);
        SetFoot("");
        card.Say("Starting", Ink.Soft);
        var installed = false;
        try
        {
            Directory.CreateDirectory(work);
            var appWork = System.IO.Path.Combine(work, nameof(Cadence));
            Directory.CreateDirectory(appWork);
            var version = await Task.Run(() => app.Install(appWork, card, testRun, closing.Token));
            if (testRun) card.Done($"Checked, version {version}. Not installed (test run).");
            else card.Done($"{(card.Damaged ? "Repaired" : "Installed")}, version {version}.", ("Open", Open));
            Log.Write($"Cadence: done, {version}");
            installed = true;
        }
        catch (OperationCanceledException) { return; }
        catch (NeedsClosing e)
        {
            Log.Write($"Cadence: {e.Message}");
            card.Failed(e.Message, true, ("Try again", Again));
        }
        catch (Problem p)
        {
            Log.Write($"Cadence: {p.Message} {p.InnerException?.Message}");
            var acts = new List<(string, Action)>();
            if (p.Retry) acts.Add(("Try again", Again));
            if (p.Page || !p.Retry) acts.Add(("Download page", () => Browse(Cadence.Page)));
            card.Failed(p.Message, false, acts.ToArray());
        }
        catch (Exception e)
        {
            Log.Write($"Cadence: unexpected: {e}");
            card.Failed("Something went wrong.", false, ("Try again", Again), ("Download page", () => Browse(Cadence.Page)));
        }
        // the old Music Tool goes only once Cadence is installed and whole; a failed Cadence leaves it as it is
        if (installed && toolHere && removeChosen) await RemoveTool();
        else Log.Write($"Music Tool: {(!toolHere ? "not here" : !removeChosen ? "kept: the box was unticked" : "kept: Cadence didn't install")}");
        // once Cadence is in, the box has done its job (a failed Cadence keeps it, dimmed, for Try again)
        if (installed) ShowChoice(false);
        Finish();
    }

    /// <summary>Removes the old Music Tool (only ever called after Cadence installed and passed its checks) and says how it went.</summary>
    async Task RemoveTool()
    {
        ShowChoice(false);
        SayNotice("Removing the old Music Tool", Ink.Soft);
        removing = true;
        try
        {
            var o = await Task.Run(() => OldMusicTool.AfterInstall(place!, toolHere, removeChosen, cadenceInstalled: true));
            if (o.Line == null) SayNotice(null);
            else if (o.Retry) SayNotice(o.Line, Ink.Amber, "Try again", RemoveAgain);
            else SayNotice(o.Line, o.Amber ? Ink.Amber : Ink.Green);
        }
        finally { removing = false; }
    }
    async void RemoveAgain()
    {
        if (closing.IsCancellationRequested || stage == Stage.Working) return;
        stage = Stage.Working;
        await RemoveTool();
        stage = Stage.Finished;
    }

    void Again()
    {
        if (closing.IsCancellationRequested || stage == Stage.Working) return;
        card.Reset();
        _ = Run();
    }

    void Finish()
    {
        stage = Stage.Finished;
        // --auto (test runs only): closes by itself a little after the end, for an unattended test
        if (testRun && Environment.GetCommandLineArgs().Contains("--auto")) DispatcherTimer.RunOnce(Close, TimeSpan.FromSeconds(3));
        if (card.Tag is "done")
        {
            SetHeading("All set", testRun ? "Test run: downloaded and checked, nothing installed." : "You'll find it in your Start menu.");
            SetButton("Close", Close);
            SetFoot("");
        }
        else
        {
            SetHeading("Not installed", "It didn't finish.");
            SetButton("Close", Close, quiet: true);
            SetFoot("", ("See what happened", () => Browse(Log.Path)));
        }
    }

    bool opening;
    /// <summary>Open, at the end: starts Cadence on its own (as the signed-in person, never elevated), and once it is running the installer closes.</summary>
    async void Open()
    {
        if (opening || closing.IsCancellationRequested || app.Here is not { } h) return;
        opening = true;
        card.Say("Opening Cadence", Ink.Soft);
        bool started;
        try { started = await Launch.Start(h.Exe, h.Folder, "Cadence", ct: closing.Token); }
        catch (OperationCanceledException) { return; }
        finally { opening = false; }
        if (started) { Close(); return; }
        card.Say("Cadence didn't start. Open it from your Start menu, or try again.", Ink.Amber, "", ("Try again", Open));
    }

    static void Browse(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) { Log.Write($"open {target}: {e.Message}"); }
    }

    void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        // an installer that has started is never cut off halfway
        if ((stage == Stage.Working && card.Tag is "installing") || removing)
        {
            e.Cancel = true;
            SetHeading("Almost done", "Closing is safe in a moment.");
            return;
        }
        closing.Cancel();
        if (!testRun) { try { Directory.Delete(work, true); } catch { } }
    }

    /// <summary>Leftovers of earlier runs that were stopped hard (a day old or more).</summary>
    void CleanOldWork()
    {
        if (testRun) return;
        try
        {
            var parent = System.IO.Path.GetDirectoryName(work)!;
            if (!Directory.Exists(parent)) return;
            foreach (var d in Directory.GetDirectories(parent))
                if (Directory.GetLastWriteTimeUtc(d) < DateTime.UtcNow.AddDays(-1)) try { Directory.Delete(d, true); } catch { }
        }
        catch { }
    }
}
