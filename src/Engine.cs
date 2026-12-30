// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace STPuzzle;

record Choice(string id, string name, string type = "model", int minWidth = 1, int minHeight = 1)
{
    public override string ToString() => type == "gpu" ? $"{id.ToUpperInvariant()} · {name}" : name;
}
record Capabilities(int minWidth, int minHeight, int? maxWidth, int? maxHeight, bool rectangular,
    bool timeLimit, int maxSolutions, bool progress, bool shuffle, bool validate, bool modelImport, bool modelExport, bool modelFolder)
{
    public bool Supports(int width, int height) => width >= minWidth && height >= minHeight &&
        width <= (maxWidth ?? int.MaxValue) && height <= (maxHeight ?? int.MaxValue) && (rectangular || width == height);
}
record Info(string name, string protocolVersion, Capabilities capabilities, Choice[]? devices, Choice[]? models, string? defaultModel);
record Position(int width, int height, int[] tiles);
record Answer([property: JsonRequired] int lowerBound, [property: JsonRequired] int? upperBound,
    [property: JsonRequired] bool optimal, string[] paths, string reason, [property: JsonRequired] long elapsedMs, long gpuStates)
{
    public void Verify(Position board, string? seed)
    {
        if (lowerBound < 0 || elapsedMs < 0 || upperBound < lowerBound || paths == null || (upperBound == null) != (paths.Length == 0) ||
            optimal != (lowerBound == upperBound) || paths.Distinct().Count() != paths.Length ||
            seed != null && (upperBound == null || upperBound > seed.Length))
            throw new InvalidDataException("引擎返回的上下界、继承结果或路径数量不一致。");
        foreach (var route in paths)
        {
            if (route.Length != upperBound) throw new InvalidDataException("引擎报告的步数与路径不符。");
            Routes.Validate(board, route);
        }
    }
}

sealed class Engine : IDisposable
{
    readonly Process process;
    readonly Action<string> trace;
    readonly Dictionary<int, TaskCompletionSource<JsonElement>> pending = new();
    readonly SemaphoreSlim writer = new(1);
    static readonly JsonSerializerOptions json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    int sequence, searchId;
    bool disposed;
    public bool Alive => !disposed && !process.HasExited;
    public event Action<Answer>? Progress;

    public Engine(string path, Action<string> log)
    {
        trace = log;
        process = Process.Start(new ProcessStartInfo(path)
        {
            WorkingDirectory = Path.GetDirectoryName(path),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        }) ?? throw new IOException("引擎无法启动");
        _ = Read(); _ = ReadDiagnostics();
    }
    async Task ReadDiagnostics()
    {
        try { while (!disposed && await process.StandardError.ReadLineAsync() is { } line) trace("! " + line); }
        catch (Exception ex) when (ex is ObjectDisposedException or IOException or InvalidOperationException) { if (!disposed) trace(ex.Message); }
    }
    async Task Read()
    {
        try
        {
            while (!disposed && await process.StandardOutput.ReadLineAsync() is { } line)
            {
                trace("← " + line);
                using var doc = JsonDocument.Parse(line);
                var r = doc.RootElement;
                if (r.GetProperty("jsonrpc").GetString() != "2.0") throw new InvalidDataException("不是 USPI 的 JSON-RPC 响应");
                if (r.TryGetProperty("method", out var m))
                {
                    if (m.GetString() == "progress")
                    {
                        var data = r.GetProperty("params");
                        if (searchId != 0 && data.GetProperty("requestId").GetInt32() == searchId)
                            Progress?.Invoke(data.Deserialize<Answer>()!);
                    }
                    continue;
                }
                if (!r.GetProperty("id").TryGetInt32(out int id) || !pending.TryGetValue(id, out var task)) continue;
                if (r.TryGetProperty("error", out var err)) task.SetException(new IOException(Explain(err.GetProperty("message").GetString()!)));
                else task.SetResult(r.GetProperty("result").Clone());
                pending.Remove(id);
            }
            if (!disposed) throw new IOException("引擎连接已关闭");
        }
        catch (Exception ex)
        {
            if (!disposed) { trace("! " + ex.Message); Fail(ex); Dispose(); }
        }
    }
    void Fail(Exception ex)
    {
        foreach (var t in pending.Values) t.TrySetException(ex);
        pending.Clear();
    }
    public async Task<JsonElement> Call(string method, object parameters)
    {
        if (!Alive) throw new IOException("引擎已退出，请重新连接。");
        int id = ++sequence;
        if (method == "solve") searchId = id;
        var t = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        string line = JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params = parameters }, json);
        pending[id] = t;
        try
        {
            await writer.WaitAsync();
            try { trace("→ " + line); await process.StandardInput.WriteLineAsync(line); await process.StandardInput.FlushAsync(); }
            finally { writer.Release(); }
            return method == "solve" ? await t.Task : await t.Task.WaitAsync(TimeSpan.FromSeconds(15));
        }
        finally
        {
            pending.Remove(id);
            if (id == searchId) searchId = 0;
        }
    }
    public async Task<Info> Initialize()
    {
        var info = (await Call("initialize", new { protocolVersion = "1.0" })).Deserialize<Info>()!;
        var c = info.capabilities;
        if (info.protocolVersion != "1.0" || string.IsNullOrWhiteSpace(info.name) || c == null ||
            c.minHeight < 1 || c.minWidth < 1 || c.maxSolutions < 1 || c.maxWidth < c.minWidth || c.maxHeight < c.minHeight)
            throw new InvalidDataException("不兼容的 USPI 版本或能力声明");
        return info;
    }
    public async Task Stop()
    {
        if (searchId != 0) await Call("stop", new { requestId = searchId });
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Fail(new OperationCanceledException());
        if (!process.HasExited) { process.StandardInput.Close(); if (!process.HasExited) process.Kill(); }
        process.Dispose();
    }
    static string Explain(string code) => code switch
    {
        "permutation" or "integer_range" => "请检查数字是否重复、遗漏或越界，空位用 0 表示。",
        "unsolvable" => "这个排列无解，请核对空格位置和数字顺序。",
        "size" => "当前引擎不支持此棋盘尺寸。",
        "busy" => "引擎正在搜索。",
        "file_exists" => "文件已存在，请换一个文件名。",
        "write_failed" => "写入失败，请检查可用空间和文件夹权限。",
        "model_format" or "model_size" or "model_value" or "model_read" => "模型不完整或与当前引擎版本不兼容。",
        _ when code.StartsWith("gpu") => "显卡计算失败，请检查驱动或切换设备。 " + code,
        _ => code
    };
}
