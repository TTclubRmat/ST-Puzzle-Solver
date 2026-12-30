// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace STPuzzle;

public partial class MainWindow : Window
{

    record Settings(string Model = "", string GpuId = "", bool GPU = false, bool Dark = false, int Colors = 0, double Tps = 5,
        int Format = 0, int Ms = 0, int MaxPaths = 4, bool Motion = true, bool Log = false, string EnginePath = "", string External = "");
    record Tool(string File, string Name) { public override string ToString() => Name; }
#if QA
    readonly string prefs=Path.Combine(AppContext.BaseDirectory,"settings-test.json");
#else
    readonly string prefs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "STPuzzle", "settings.json");
#endif
    Settings cfg = new();

    Engine? client;
    Info? info;
    Capabilities Caps => info!.capabilities;
    readonly List<Tool> engines = [];
    Tool? selected;
    Choice[] gpus = [], cpus = [], models = [];
    bool running, connecting, closing, editingSeed, ready, changing;
    readonly Queue<string> logs = new();
    Answer? result;
    Position BoardData => new(n, initial.Length / n, initial);
    string? seed;
    readonly DispatcherTimer toast = new() { Interval = TimeSpan.FromSeconds(3) };
    readonly Stopwatch playback = new();
    int playStart;
    bool invalidLimit;
    int n = 5, at;
    int[] initial = [3, 1, 20, 21, 6, 12, 22, 16, 5, 24, 9, 8, 23, 2, 17, 0, 15, 18, 10, 11, 7, 4, 19, 14, 13];
    int[] shown = [];
    string path = "";

    bool HasGpu => gpus.Length > 0;
    bool UsingGpu => HasGpu && (cfg.GPU || cpus.Length == 0);
    public MainWindow()
    {
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 8);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width - 8);
        StateChanged += (_, _) =>
        {
            bool max = WindowState == WindowState.Maximized;
            Frame.Margin = new Thickness(max ? 8 : 0);
            Zoom.Content = max ? "\uE923" : "\uE922";
        };
        toast.Tick += (_, _) => { toast.Stop(); ToastBox.Visibility = Visibility.Collapsed; };
        Board.Pressed += i =>
        {
            if (running || connecting) return;
            var a = (int[])shown.Clone();
            int z = Array.IndexOf(a, 0);
            (a[z], a[i]) = (a[i], a[z]);
            NewBoard(new Position(n, a.Length / n, a), cfg.Motion ? 125 : 0);
        };
        Moves.Pressed += i => Jump(i);
        PathScroll.ScrollChanged += (_, e) => Moves.Viewport(e.VerticalOffset, e.ViewportHeight);
        foreach (int ms in new[] { 0, 1000, 5000, 10000 })
        {
            var button = new Button { Tag = ms, Content = ms == 0 ? "不限" : $"{ms / 1000}秒", Height = 32, FontSize = 12, Padding = new Thickness(0) };
            button.Click += (_, _) => Limit.Text = ms.ToString();
            Presets.Children.Add(button);
        }
    }
    async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            if (File.Exists(prefs)) cfg = JsonSerializer.Deserialize<Settings>(File.ReadAllText(prefs)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { Notify("读取设置失败，使用默认设置"); }

        SetRate(Math.Clamp(cfg.Tps, .1, 1000));
        Limit.Text = Math.Max(cfg.Ms, 0).ToString();
        Board.Palette = Math.Clamp(cfg.Colors, 0, 2);
        PathMode.ItemsSource = new[] { "压缩  ·  L3", "展开  ·  LLL", "方向箭头" };
        PathMode.SelectedIndex = Math.Clamp(cfg.Format, 0, 2);
        Palette.ItemsSource = new[] { "经典 M.110", "海蓝", "松绿" };
        if (cfg.Dark) PaintTheme();
        Engines.IsEnabled = Solve.IsEnabled = false;
        foreach (var v in new[] { "5.5", "5.4" })
        {
            string name = "Stellar Tide Engine " + v;
            string file = Path.Combine(AppContext.BaseDirectory, "Engines", v, name + ".exe");
            if (File.Exists(file)) engines.Add(new Tool(file, name));
        }
        if (File.Exists(cfg.External) && !engines.Any(t => t.File == cfg.External))
            engines.Add(new Tool(cfg.External, Path.GetFileNameWithoutExtension(cfg.External)));
        ClearAnswer();
        var first = engines.FirstOrDefault(t => t.File == cfg.EnginePath) ?? engines.FirstOrDefault();
        if (first == null) { Hint.Text = "请在设置中载入 USPI 引擎。"; return; }
        if (await Connect(first) && n == 5 && initial.Length == 25 && info!.name.StartsWith("Stellar Tide Engine ")) await Search();
#if QA
        await Exercise();
#endif
    }
    void OnClosed(object sender, EventArgs e)
    {
        closing = true; Stop(); client?.Dispose();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(prefs)!);
            File.WriteAllText(prefs, JsonSerializer.Serialize(cfg));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine(ex.Message); }
    }

    async Task<bool> Connect(Tool tool)
    {
        if (running || connecting) return false;
        connecting = true; Controls();
        Engine? candidate = null;
        try
        {
            candidate = new Engine(tool.File, Log);
            var next = await candidate.Initialize();
            if (closing) return false;
            var cap = next.capabilities;
            int w = cap.rectangular ? cap.minWidth : Math.Max(cap.minWidth, cap.minHeight);
            int h = cap.rectangular ? cap.minHeight : w;
            if (!cap.Supports(w, h) || (long)w * h > 1_000_000) throw new IOException("此引擎的最小棋盘超过当前界面的显示范围。");
            client?.Dispose(); client = candidate; candidate = null;
            client.Progress += Report;
            info = next;
            NoLimit.Visibility = cap.timeLimit ? Visibility.Collapsed : Visibility.Visible;
            LimitBox.Visibility = Presets.Visibility = cap.timeLimit ? Visibility.Visible : Visibility.Hidden;
            selected = tool with { Name = next.name };
            engines.RemoveAll(t => t.File == tool.File);
            engines.Add(selected);
            cfg = cfg with { EnginePath = tool.File };
            changing = true;
            Engines.ItemsSource = engines.OrderByDescending(t => t.Name).ToArray(); Engines.SelectedItem = selected;
            Engines.ToolTip = next.name + "  ·  USPI " + next.protocolVersion;
            SetModels(next.models ?? [], cfg.Model, next.defaultModel);
            ready = true;
            var b = BoardData;
            if (!cap.Supports(b.width, b.height))
            {
                var a = Enumerable.Range(1, w * h).ToArray(); a[^1] = 0;
                NewBoard(new Position(w, h, a));
            }
            else { Devices(); Sizes(); }
            if (result == null) ClearAnswer();
            return true;
        }
        catch (Exception ex)
        {
            if (!ready) Hint.Text = ex.Message;
            Notify("连接失败  " + ex.Message);
            changing = true; Engines.SelectedItem = selected;
            return false;
        }
        finally { candidate?.Dispose(); changing = false; connecting = false; Controls(); }
    }
    async void SelectEngine(object sender, SelectionChangedEventArgs e)
    {
        if (!changing && Engines.SelectedItem is Tool tool && tool != selected) await Connect(tool);
    }
    void Controls()
    {
        bool idle = !running && !connecting;
        Options.IsEnabled = Engines.IsEnabled = idle && ready;
        Browse.IsEnabled = idle;
        Randomize.IsEnabled = idle && ready && Caps.shuffle;
        SizeList.IsEnabled = Randomize.IsEnabled;
        SeedButton.IsEnabled = idle && ready;
        Solve.IsEnabled = ready && !connecting && (running || !Caps.timeLimit || !invalidLimit);
        SolveLabel.Text = running ? "停止并保留结果" : seed != null ? "继续探索" : "开始求解";
        SolveIcon.Text = running ? "\uE71A" : "\uE945";
        Solve.ToolTip = running ? "停止并保留当前最好路线" : ready && Caps.timeLimit && cfg.Ms > 0 ? $"搜索上限 {cfg.Ms} 毫秒" : "不设时间上限";
    }
    void SetModels(Choice[] list, string preferred, string? fallback = null)
    {
        models = list;
        changing = true;
        ModelList.ItemsSource = list.Length > 0 ? list : [new Choice("", "无需模型")];
        ModelList.SelectedItem = list.FirstOrDefault(x => x.id == preferred) ?? list.FirstOrDefault(x => x.id == fallback) ?? ModelList.Items[0];
        ModelList.IsEnabled = list.Length > 0;
        cfg = cfg with { Model = ((Choice)ModelList.SelectedItem).id };
        Manage.IsEnabled = Caps.modelImport || Caps.modelExport;
        ImportButton.IsEnabled = Caps.modelImport;
        FolderButton.IsEnabled = Caps.modelFolder;
        ExportButton.IsEnabled = Caps.modelExport;
        changing = false;
    }
    void Devices()
    {
        changing = true;
        var supported = (info?.devices ?? []).Where(d => d.minWidth <= n && d.minHeight <= initial.Length / n);
        gpus = supported.Where(d => d.type == "gpu").ToArray();
        cpus = supported.Where(d => d.type != "gpu").ToArray();
        bool use = UsingGpu;
        Gpu.IsEnabled = HasGpu; Cpu.IsEnabled = cpus.Length > 0;
        ToolTipService.SetShowOnDisabled(Gpu, true);
        Gpu.ToolTip = HasGpu ? "使用选定显卡" : "当前棋盘或引擎未启用 GPU";
        foreach (var b in new[] { Cpu, Gpu })
        {
            bool active = (b == Gpu) == use;
            b.SetResourceReference(BackgroundProperty, active ? "Card" : "Soft");
            b.SetResourceReference(ForegroundProperty, active ? "InkBlue" : "Sub");
            b.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
        }
        Choice[] list = use ? gpus : cpus;
        DeviceList.ItemsSource = list.Length == 0 ? [new Choice("", "由引擎管理")] : list;
        DeviceList.SelectedItem = list.FirstOrDefault(x => x.id == cfg.GpuId) ?? DeviceList.Items[0];
        DeviceList.ToolTip = DeviceList.SelectedItem.ToString();
        DeviceList.IsEnabled = list.Length > 0;
        changing = false;
    }
    void Changed(object sender, SelectionChangedEventArgs e)
    {
        if (changing || !ready) return;
        if (sender == ModelList && ModelList.SelectedItem is Choice m) cfg = cfg with { Model = m.id };
        if (sender == DeviceList && DeviceList.SelectedItem is Choice d)
        {
            DeviceList.ToolTip = d.ToString(); cfg = cfg with { GpuId = d.id };
        }
    }
    void OnCPU(object sender, RoutedEventArgs e) { cfg = cfg with { GPU = false }; Devices(); }
    void OnGPU(object sender, RoutedEventArgs e) { cfg = cfg with { GPU = true }; Devices(); }
    void ClearAnswer(double animate = 0)
    {
        result = null; seed = null; path = "";
        Steps.Text = "—"; State.Text = "等待求解"; Elapsed.Text = ""; Elapsed.ToolTip = null;
        Badge.SetResourceReference(Border.BackgroundProperty, "Soft");
        State.SetResourceReference(ForegroundProperty, "Sub");
        Range.Text = $"{initial.Length - 1}p  ·  {n} × {initial.Length / n}";
        Hint.Text = "求解后可点击路径定位到对应步骤";
        Solutions.Visibility = Visibility.Collapsed;
        Jump(0, false, animate); Controls();
    }
    async void Run(object sender, RoutedEventArgs e)
    {
        if (!ready || connecting) return;
        if (!running && Caps.timeLimit && invalidLimit) { Notify("请输入非负整数毫秒数，0 表示不限时"); return; }
        if (running)
        {
            Solve.IsEnabled = false;
            try { await client!.Stop(); }
            catch (Exception ex) { Notify(ex.Message); }
            finally { Solve.IsEnabled = true; }
            return;
        }
        await Search();
    }
    async Task Search()
    {
        if (running || !ready || connecting) return;
        if (client?.Alive != true && selected != null && !await Connect(selected)) return;
        running = true; Controls(); Stop();
        State.Text = "求解中"; Hint.Text = path.Length == 0 ? "正在搜索路径…" : "";
        try
        {
            var reply = await client!.Call("solve", new
            {
                board = BoardData,
                modelId = models.Length > 0 ? cfg.Model : null,
                deviceId = cpus.Length + gpus.Length > 0 ? ((Choice)DeviceList.SelectedItem).id : null,
                maxSolutions = Math.Clamp(cfg.MaxPaths, 1, Caps.maxSolutions),
                timeLimitMs = Caps.timeLimit && cfg.Ms > 0 ? (int?)cfg.Ms : null,
                incumbent = seed
            });
            var answer = reply.Deserialize<Answer>()!;
            if (answer.reason is not ("stopped" or "completed" or "timeout")) throw new InvalidDataException("无效的 USPI 终态。");
            Report(answer);
        }
        catch (Exception ex)
        {
            State.Text = "未完成"; if (seed == null) Hint.Text = ex.Message; else Notify(ex.Message);
        }
        finally { running = false; Controls(); }
    }
    void Report(Answer a)
    {
        a.Verify(BoardData, seed);
        if (a.paths.Length > Math.Clamp(cfg.MaxPaths, 1, Caps.maxSolutions)) throw new InvalidDataException("引擎返回了超出请求数量的路径。");
        bool active = a.reason == "searching";
        result = a;
        if (a.paths.Length > 0) seed = a.paths[0];
        string title = a.optimal ? "最短解" : seed == null ? "暂无解记录" : "可行解";
        State.Text = active ? "求解中" : title;
        Steps.Text = a.upperBound?.ToString() ?? "—";
        Badge.SetResourceReference(Border.BackgroundProperty, active ? "Soft" : "Mint");
        State.SetResourceReference(ForegroundProperty, active ? "InkBlue" : "Green");
        Range.Text = a.optimal ? $"已验证最短步数为 {a.lowerBound} 步" : $"最短步数范围  {a.lowerBound} ～ {a.upperBound?.ToString() ?? "未知"}";
        Elapsed.Text = (a.reason switch { "timeout" => "已到时  ", "stopped" => "已停止  ", "imported" => "已导入", _ => "" }) +
            (a.reason == "imported" ? "" : $"{a.elapsedMs / 1000.0:0.00} 秒");
        Elapsed.ToolTip = info!.name + (a.gpuStates > 0 ? $" · GPU 评估 {a.gpuStates:N0} 个局面" : "");
        Hint.Text = seed == null ? (active ? "正在搜索路径…" : "尚未找到合法路线") : seed.Length == 0 ? "棋盘已复原" : "";
        changing = true;
        Solutions.ItemsSource = Enumerable.Range(1, a.paths.Length).Select(i => $"路线 {i} / {a.paths.Length}").ToArray();
        Solutions.SelectedIndex = a.paths.Length > 0 ? 0 : -1;
        Solutions.Visibility = a.paths.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        changing = false;
        if (path != seed || at == 0) { path = seed ?? ""; Jump(0); }
    }
    void ChoosePath(object sender, SelectionChangedEventArgs e)
    {
        if (changing || result == null || Solutions.SelectedIndex < 0) return;
        path = result.paths[Solutions.SelectedIndex]; Jump(0);
    }
    void FormatPath(object sender, SelectionChangedEventArgs e)
    {
        if (PathMode.SelectedIndex < 0) return;
        cfg = cfg with { Format = PathMode.SelectedIndex }; Moves.Show(path, at, cfg.Format);
        Copy.ToolTip = cfg.Format == 0 ? "复制压缩路径" : "复制完整 UDLR 路径";
    }
    void Sizes()
    {
        changing = true;
        int top = Math.Min(100, Math.Min(Caps.maxWidth ?? 100, Caps.maxHeight ?? 100));
        var sizes = Enumerable.Range(1, top).Where(i => Caps.Supports(i, i)).Select(i => (i, i)).ToList();
        if (Caps.rectangular)
        {
            for (int w = Caps.minWidth; w <= Math.Min(top, 10); w++)
                for (int h = Caps.minHeight; h <= Math.Min(top, 10); h++)
                    if (w != h && Caps.Supports(w, h)) sizes.Add((w, h));
        }
        var current = (n, initial.Length / n);
        if (!sizes.Contains(current)) sizes.Add(current);
        SizeList.ItemsSource = sizes.Select(s => $"{s.Item1} × {s.Item2}").ToArray();
        SizeList.SelectedIndex = sizes.IndexOf(current);
        changing = false;
    }
    void NewBoard(Position b, double animate = 0)
    {
        Routes.CheckBoard(b);
        if (!Caps.Supports(b.width, b.height)) throw new InvalidDataException("当前引擎不支持此尺寸。");
        n = b.width; initial = b.tiles;
        Sizes(); Devices();
        ClearAnswer(animate);
    }
    async Task RandomBoard(int width, int height)
    {
        if (running || connecting || !ready || !Caps.shuffle) return;
        connecting = true; Controls();
        try
        {
            var b = (await client!.Call("board.shuffle", new { width, height })).Deserialize<Position>()!;
            if (b.width != width || b.height != height) throw new InvalidDataException("引擎返回了不同的尺寸");
            NewBoard(b);
        }
        catch (Exception ex) { Notify(ex.Message); Sizes(); }
        finally { connecting = false; Controls(); }
    }
    async void ResizePuzzle(object sender, SelectionChangedEventArgs e)
    {
        if (changing || SizeList.SelectedItem is not string s) return;
        var d = s.Split('×'); await RandomBoard(int.Parse(d[0]), int.Parse(d[1]));
    }
    async void Shuffle(object sender, RoutedEventArgs e) => await RandomBoard(n, initial.Length / n);
    void LimitChanged(object sender, TextChangedEventArgs e)
    {
        invalidLimit = !int.TryParse(Limit.Text, out int ms) || ms < 0;
        if (!invalidLimit) cfg = cfg with { Ms = ms };
        LimitBox.BorderBrush = invalidLimit ? Brushes.IndianRed : Brushes.Transparent;
        foreach (Button b in Presets.Children)
        {
            bool on = !invalidLimit && (int)b.Tag == ms;
            b.SetResourceReference(BackgroundProperty, on ? "Blue" : "Soft");
            if (on) b.Foreground = Brushes.White;
            else b.SetResourceReference(ForegroundProperty, "Sub");
        }
        Controls();
    }
    void SelectNumber(object sender, KeyboardFocusChangedEventArgs e) => Dispatcher.BeginInvoke(() => ((TextBox)sender).SelectAll());
    void SetRate(double tps)
    {
        cfg = cfg with { Tps = tps };
        Rate.Text = tps.ToString("0.###");
        if (playback.IsRunning) { playStart = at; playback.Restart(); }
    }
    void CommitRate(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (double.TryParse(Rate.Text, out var tps) && tps is >= .1 and <= 1000) SetRate(Math.Round(tps, 3));
        else { SetRate(cfg.Tps); Notify("播放速度范围为 0.1 ～ 1000 TPS"); }
    }
    void RateMenu(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = Rate, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (double tps in new[] { .5, 1, 2, 3, 5, 10, 15, 20, 30, 60, 120 })
        {
            var item = new MenuItem { Header = $"{tps} TPS", IsChecked = cfg.Tps == tps };
            item.Click += (_, _) => SetRate(tps);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
    void PlaybackFrame(object? sender, EventArgs e)
    {
        if (!playback.IsRunning) return;
        int target = playStart + (int)Math.Floor(playback.Elapsed.TotalSeconds * cfg.Tps);
        if (target > at) Jump(target, true);
    }
    void Stop()
    {
        if (playback.IsRunning) CompositionTarget.Rendering -= PlaybackFrame;
        playback.Reset(); Play.Content = "\uE768";
    }
    void TogglePlay(object sender, RoutedEventArgs e)
    {
        if (playback.IsRunning) { Stop(); return; }
        if (path.Length == 0) return;
        if (at == path.Length) Jump(0);
        Play.Content = "\uE769"; playStart = at; playback.Restart(); CompositionTarget.Rendering += PlaybackFrame;
    }
    void Jump(int target, bool auto = false, double animate = 0)
    {
        target = Math.Clamp(target, 0, path.Length);
        int delta = target - at;
        if (!auto || target == path.Length) Stop();
        int[] frame = (int[])initial.Clone();
        int z = Array.IndexOf(frame, 0);
        for (int k = 0; k < target; k++)
        {
            int j = z + (path[k] switch { 'U' => -n, 'D' => n, 'L' => -1, _ => 1 });
            (frame[z], frame[j]) = (frame[j], frame[z]); z = j;
        }
        at = target; shown = frame;
        Board.Show(shown, n, !cfg.Motion ? 0 : animate > 0 ? animate : path.Length > 0 && Math.Abs(delta) == 1 ? Math.Min(140, 830 / cfg.Tps) : 0);
        changing = true; Scrub.Maximum = Math.Max(1, path.Length); Scrub.Value = at; changing = false;
        Progress.Text = $"{at} / {path.Length}";
        Scrub.IsEnabled = Play.IsEnabled = Copy.IsEnabled = path.Length > 0;
        Prev.IsEnabled = First.IsEnabled = at > 0;
        Next.IsEnabled = Last.IsEnabled = at < path.Length;
        Moves.Show(path, at, cfg.Format);
        double y = Moves.RowTop;
        if (at == 0 || y < PathScroll.VerticalOffset) PathScroll.ScrollToVerticalOffset(y);
        else if (y + 38 > PathScroll.VerticalOffset + PathScroll.ViewportHeight)
            PathScroll.ScrollToVerticalOffset(y + 38 - PathScroll.ViewportHeight);
    }
    void Seek(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!changing) Jump((int)e.NewValue); }
    void ToStart(object sender, RoutedEventArgs e) => Jump(0);
    void Back(object sender, RoutedEventArgs e) => Jump(at - 1);
    void Forward(object sender, RoutedEventArgs e) => Jump(at + 1);
    void ToEnd(object sender, RoutedEventArgs e) => Jump(path.Length);
}
