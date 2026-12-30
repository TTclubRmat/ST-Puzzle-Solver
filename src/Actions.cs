// SPDX-License-Identifier: MPL-2.0
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace STPuzzle;

public partial class MainWindow
{
    void Notify(string message)
    {
        ToastText.Text = message; ToastBox.Visibility = Visibility.Visible;
        toast.Stop(); toast.Start();
    }
    void Dialog(string title, string desc, Visibility edit = Visibility.Collapsed, Visibility models = Visibility.Collapsed)
    {
        Stop(); Error.Text = ""; SettingsTools.Visibility = LogTools.Visibility = Visibility.Collapsed;
        DialogTitle.Text = title; Description.Text = desc;
        EditTools.Visibility = edit; ModelTools.Visibility = models;
        Workspace.IsEnabled = false; Shade.Visibility = Visibility.Visible;
    }
    void Dismiss(object sender, RoutedEventArgs e)
    {
        Shade.Visibility = Visibility.Collapsed; Workspace.IsEnabled = true;
        Focus();
    }
    string BoardText() => string.Join(Environment.NewLine, shown.Chunk(n).Select(row => string.Join(" ", row.Select(x => x.ToString().PadLeft(n >= 4 ? 2 : 1)))));
    void CopyText(string s, string message)
    {
        try { Clipboard.SetText(s); Notify(message); }
        catch (System.Runtime.InteropServices.COMException) { Notify("剪贴板正忙，请重试"); }
    }
    void CopyBoard(object sender, RoutedEventArgs e) => CopyText(BoardText(), "已复制当前棋盘");
    void CopyPath(object sender, RoutedEventArgs e) => CopyText(Moves.CopyText, "已复制空格移动路径");

    void Edit(object sender, RoutedEventArgs e)
    {
        if (!ready || running || connecting) { Notify("请先连接引擎并停止当前搜索"); return; }
        editingSeed = false;
        Dialog("编辑棋盘", "空位填 0，数字用空格或逗号分隔。" + (Caps.rectangular ? "支持矩形，每行输入一排。" : "自动识别方阵阶数。"), Visibility.Visible);
        ApplyButton.Content = "应用棋盘";
        Input.Text = BoardText(); Input.Focus(); Input.SelectAll();
    }
    void Seed(object sender, RoutedEventArgs e)
    {
        editingSeed = true;
        Dialog("导入已有解", "以起始棋盘为准，输入空格移动路线。支持 RUL3URD 和 RULLLURD。继续探索时会保留已验证的较短解。", Visibility.Visible);
        ApplyButton.Content = "验证并载入"; Input.Text = seed ?? ""; Input.Focus(); Input.SelectAll();
    }
    void Paste(object sender, RoutedEventArgs e)
    {
        try { if (Clipboard.ContainsText()) Input.Text = Clipboard.GetText(); else Error.Text = "剪贴板里没有文本。"; }
        catch (System.Runtime.InteropServices.COMException) { Error.Text = "剪贴板正忙，请重试"; }
    }

    async void Apply(object sender, RoutedEventArgs e)
    {
        if (!EditTools.IsEnabled || !ready || running || connecting) return;
        EditTools.IsEnabled = false;
        try
        {
            if (editingSeed)
            {
                string route = Routes.Expand(Input.Text);
                Routes.Validate(BoardData, route);
                if (seed != null && route.Length > seed.Length) throw new InvalidDataException("现有路线更短，已保留。");
                if (Caps.validate) await client!.Call("board.validate", new { board = BoardData, path = route });
                int lower = result?.lowerBound ?? 0;
                Report(new Answer(lower, route.Length, lower == route.Length, [route], "imported", 0, 0)); Controls();
            }
            else
            {
                var rows = Input.Text.Split(['\n', ';', '；'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(row => row.Split([' ', '\r', '\t', ',', '，', '[', ']'], StringSplitOptions.RemoveEmptyEntries)).Where(row => row.Length > 0).ToArray();
                var tiles = rows.SelectMany(x => x).Select(int.Parse).ToArray();
                if (tiles.Length == 0) throw new InvalidDataException("请输入棋盘");
                int w = rows.Length == 1 ? (int)Math.Sqrt(tiles.Length) : rows[0].Length;
                if (rows.Length > 1 && rows.Any(row => row.Length != w)) throw new InvalidDataException("每行应有相同个数的数字。");
                var b = new Position(w, tiles.Length / w, tiles);
                Routes.CheckBoard(b);
                if (!Caps.Supports(b.width, b.height)) throw new InvalidDataException("当前引擎不支持此棋盘尺寸。");
                if (Caps.validate) await client!.Call("board.validate", new { board = b });
                NewBoard(b);
            }
            Dismiss(sender, e);
        }
        catch (Exception ex) { Error.Text = ex is FormatException or OverflowException ? "请检查输入的数字。" : ex.Message; }
        finally { EditTools.IsEnabled = true; }
    }
    void Models(object sender, RoutedEventArgs e)
    {
        Dialog("模型管理", "模型格式由当前引擎决定。载入成功后自动选用新模型。", models: Visibility.Visible);
        Installed.ItemsSource = models; Installed.SelectedItem = ModelList.SelectedItem;
    }
    string Filter => info?.name.StartsWith("Stellar Tide Engine ") == true ? "Stellar Tide 模型 (*.stmodel)|*.stmodel" : "模型文件 (*.*)|*.*";
    async void Export(object sender, RoutedEventArgs e)
    {
        if (Installed.SelectedItem is not Choice item) { Notify("请先选择要导出的模型"); return; }
        var dlg = new SaveFileDialog { Filter = Filter, FileName = item.name + (Filter.Contains("stmodel") ? ".stmodel" : ""), OverwritePrompt = false };
        if (dlg.ShowDialog(this) != true) return;
        if (File.Exists(dlg.FileName)) { Notify("请使用新文件名"); return; }
        ModelTools.IsEnabled = false;
        try { await client!.Call("model.export", new { modelId = item.id, path = dlg.FileName }); Notify("模型已导出"); }
        catch (Exception ex) { Notify(ex.Message); }
        finally { ModelTools.IsEnabled = true; }
    }
    async Task LoadFile(string file)
    {
        if (!ready || running || connecting || !ModelTools.IsEnabled || !Caps.modelImport) return;
        ModelTools.IsEnabled = false;
        try
        {
            var response = await client!.Call("model.import", new { path = file });
            SetModels(response.GetProperty("models").Deserialize<Choice[]>()!, response.GetProperty("modelId").GetString()!);
            Dismiss(this, new RoutedEventArgs()); Notify("已载入 " + Path.GetFileNameWithoutExtension(file));
        }
        catch (Exception ex) { Notify(ex.Message); }
        finally { ModelTools.IsEnabled = true; }
    }
    async void ImportFolder(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "选择模型文件夹" };
        if (dlg.ShowDialog(this) == true) await LoadFile(dlg.FolderName);
    }
    async void Import(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = Filter };
        if (dlg.ShowDialog(this) == true) await LoadFile(dlg.FileName);
    }
    async void FileDrop(object sender, DragEventArgs e)
    {
        if (EditTools.IsVisible) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length == 1 && files[0].EndsWith(".stmodel", StringComparison.OrdinalIgnoreCase))
            await LoadFile(files[0]);
        else Notify("请拖入一个 .stmodel 权重包");
    }
    void Colors(object sender, RoutedEventArgs e)
    {
        Board.Palette = (Board.Palette + 1) % 3;
        cfg = cfg with { Colors = Board.Palette }; Board.InvalidateVisual();
        Notify(new[] { "经典 M.110", "海蓝", "松绿" }[Board.Palette]);
    }
    void PaintTheme()
    {
        string[] keys = ["Page", "Card", "Ink", "Sub", "Soft", "Line", "Blue", "InkBlue", "Mint", "Green"];
        string[] colors = cfg.Dark ?
            ["111622", "1B2334", "F1F5FF", "B6C2D9", "28334A", "36445F", "4568DA", "9DB8FF", "163C39", "85E5C7"] :
            ["F5F7FE", "FFFFFF", "19233E", "606B85", "EFF2FC", "E3E8F5", "3459DD", "3459DD", "E1F7EF", "087859"];
        for (int i = 0; i < keys.Length; i++)
            Application.Current.Resources[keys[i]] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + colors[i]));
        Dark.Content = cfg.Dark ? "\uE706" : "\uE708";
        Board.InvalidateVisual(); Moves.InvalidateVisual();
    }
    void Theme(object sender, RoutedEventArgs e) { cfg = cfg with { Dark = !cfg.Dark }; PaintTheme(); }

    void Preferences(object sender, RoutedEventArgs e)
    {
        var cap = info?.capabilities;
        var summary = cap == null ? "选择可信的 USPI 引擎程序。" : $"{info!.name}　·　{(cap.rectangular ? "支持矩形" : "仅方阵")}　·　USPI 1.0";
        Dialog("引擎与偏好设置", summary);
        SettingsTools.Visibility = Visibility.Visible;
        int max = Math.Min(cap?.maxSolutions ?? 1, 1024);
        Count.ItemsSource = Enumerable.Range(1, max);
        Count.SelectedIndex = Math.Clamp(cfg.MaxPaths, 1, max) - 1;
        Count.IsEnabled = max > 1;
        Palette.SelectedIndex = Board.Palette;
        Record.IsChecked = cfg.Log; Motion.IsChecked = cfg.Motion;
    }
    void SavePreferences(object sender, RoutedEventArgs e)
    {
        cfg = cfg with
        {
            MaxPaths = Count.IsEnabled ? Count.SelectedIndex + 1 : cfg.MaxPaths,
            Log = Record.IsChecked == true,
            Motion = Motion.IsChecked == true,
            Colors = Palette.SelectedIndex
        };
        Board.Palette = cfg.Colors; Board.InvalidateVisual();
        Controls(); Dismiss(sender, e);
    }
    async void BrowseEngine(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "选择可信的 USPI 可执行程序", Filter = "USPI 引擎 (*.exe)|*.exe|所有文件|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        if (await Connect(new Tool(dlg.FileName, Path.GetFileNameWithoutExtension(dlg.FileName))))
        {
            cfg = cfg with { External = dlg.FileName }; Dismiss(sender, e);
        }
    }
    void Log(string line)
    {
        if (!cfg.Log) return;
        logs.Enqueue($"{DateTime.Now:HH:mm:ss.fff}  " + line);
        while (logs.Count > 250) logs.Dequeue();
        if (LogTools.IsVisible) RefreshLog();
    }
    void RefreshLog() { LogText.Text = string.Join(Environment.NewLine, logs); LogText.ScrollToEnd(); }
    void ShowLog(object sender, RoutedEventArgs e)
    {
        Dialog("USPI 通信日志", "仅在内存中保留最近 250 条收发记录。记录中可能含棋盘、路径和本地文件名。");
        LogTools.Visibility = Visibility.Visible; LogToggle.IsChecked = cfg.Log; RefreshLog();
    }
    void ToggleLog(object sender, RoutedEventArgs e) { cfg = cfg with { Log = LogToggle.IsChecked == true }; }
    void ClearLog(object sender, RoutedEventArgs e) { logs.Clear(); RefreshLog(); }
    void CopyLog(object sender, RoutedEventArgs e) => CopyText(LogText.Text, "已复制日志");
    void Help(object sender, RoutedEventArgs e) => Dialog("使用说明",
        "点击空格旁的数字移动。路径中的 U、D、L、R 代表空格上、下、左、右移动。L3 表示连续向左三步。点击一组动作可跳到该组末尾。\n\n" +
        "Enter　求解或停止　　　空格　播放或暂停\n← / →　前后单步　　　 Home / End　起点或终点\nCtrl + E　编辑棋盘　　 Ctrl + R　随机打乱\nCtrl + C　复制棋盘　　 Ctrl + V　粘贴棋盘\nCtrl + Enter　应用编辑　 Esc　关闭弹窗或停止\n\n" +
        "时间上限填 0 表示不限时。TPS 是每秒移动格数，可直接输入。切换引擎、模型或设备后，继续探索会继承已有路线。重新应用起始棋盘即可从头搜索。");
    void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Maximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Exit(object sender, RoutedEventArgs e) => Close();
    void KeyInput(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement == Rate || Keyboard.FocusedElement == Limit)
        {
            if (e.Key == Key.Escape) { Rate.Text = cfg.Tps.ToString(); Limit.Text = cfg.Ms.ToString(); }
            if (e.Key is Key.Escape or Key.Enter) { Keyboard.ClearFocus(); e.Handled = true; }
            return;
        }
        if (Engines.IsDropDownOpen || Solutions.IsDropDownOpen || Count.IsDropDownOpen || Palette.IsDropDownOpen || PathMode.IsDropDownOpen || SizeList.IsDropDownOpen || DeviceList.IsDropDownOpen || ModelList.IsDropDownOpen) return;
        bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        if (Shade.IsVisible)
        {
            if (e.Key == Key.Escape) Dismiss(sender, e);
            else if (EditTools.IsVisible && ctrl && e.Key == Key.Enter) Apply(sender, e);
            else return;
        }
        else if (ctrl)
        {
            switch (e.Key)
            {
                case Key.E: Edit(sender, e); break;
                case Key.V: Edit(sender, e); if (EditTools.IsVisible) Paste(sender, e); break;
                case Key.C: CopyBoard(sender, e); break;
                case Key.R: Shuffle(sender, e); break;
                default: return;
            }
        }
        else if (Keyboard.Modifiers == ModifierKeys.None)
        {
            switch (e.Key)
            {
                case Key.F1: Help(sender, e); break;
                case Key.Home: case Key.End: Jump(e.Key == Key.Home ? 0 : path.Length); break;
                case Key.Left: case Key.Right: Jump(at + (e.Key == Key.Left ? -1 : 1)); break;
                case Key.Space: if (!e.IsRepeat) TogglePlay(sender, e); break;
                case Key.Enter: if (!e.IsRepeat) Run(sender, e); break;
                case Key.Escape: if (running) Run(sender, e); else Stop(); break;
                default: return;
            }
        }
        else return;
        e.Handled = true;
    }
}
