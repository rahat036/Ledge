using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;
using Ledge.Core;
using Ledge.Platform;

namespace Ledge.Ai;

internal enum AiState { Off, Downloading, Ready }

/// <summary>The model of the user's choice, by its exact name in Microsoft's list, so it is always the same one.</summary>
/// <param name="Megabytes">What is downloaded and stays on the disk.</param>
/// <param name="Memory">What the computer should have, in GB.</param>
internal sealed record AiModel(string Name, string Id, int Megabytes, int Memory);

/// <summary>
/// The user's side of AI. The model runs in a second process that starts with the first question and ends when it
/// has not been needed for a while, so AI costs no memory in between.
/// </summary>
internal sealed class Ai : Observable, IDisposable
{
    private static readonly TimeSpan IdleFor = TimeSpan.FromMinutes(5);

    private readonly Settings _settings;
    private readonly bool _demo;
    private readonly DispatcherTimer _idle = new() { Interval = IdleFor };
    private readonly SemaphoreSlim _one = new(1);
    private Process? _process;
    private Action<AiNews>? _hear;
    private CancellationTokenSource? _download;
    private int _lastId;
    private AiState _state;
    private double _progress;
    private string _status = "";

    public Ai(Settings settings, bool demo)
    {
        (_settings, _demo) = (settings, demo);
        _state = demo || (settings.UseAi && IsInstalled) ? AiState.Ready : AiState.Off;
        _idle.Tick += (_, _) => Rest();
    }

    /// <summary>Written when everything has arrived, so half a download never counts.</summary>
    private static string Finished => Path.Combine(AiFiles.Folder, "ready.txt");
    private static bool Has(AiModel model) => File.Exists(Finished) && File.ReadAllLines(Finished).Contains(model.Id) && PackageFiles.AreThere(AiFiles.EngineFiles, AiFiles.Engine);
    public bool IsInstalled => Has(AiModels.Commands);

    public AiState State { get => _state; private set { if (Set(ref _state, value)) Raise(nameof(IsReady)); } }
    public bool IsReady => _state == AiState.Ready;
    /// <summary>Help with copied texts needs a model of its own.</summary>
    public bool IsReadyForTexts => IsReady && (_demo || Has(AiModels.Texts));
    /// <summary>From 0 to 1.</summary>
    public double Progress { get => _progress; private set => Set(ref _progress, value); }
    public string Status { get => _status; private set => Set(ref _status, value); }

    // ---- turning it on and off

    public Task TurnOnAsync() => GetAsync(AiModels.Commands);
    public Task AddTextsAsync() => GetAsync(AiModels.Texts);

    private async Task GetAsync(AiModel model)
    {
        if (_state == AiState.Downloading) return;
        if (Has(model))
        {
            Use(true);
            return;
        }
        if (Trouble(model) is { } trouble)
        {
            Status = trouble;
            return;
        }
        var before = _state;
        State = AiState.Downloading;
        _download = new CancellationTokenSource();
        var cancel = _download.Token;
        try
        {
            Status = "Getting Foundry Local from Microsoft…";
            Progress = 0;
            var part = AiFiles.EngineFiles.Sum(f => f.Size) / 1e6 / (AiFiles.EngineFiles.Sum(f => f.Size) / 1e6 + model.Megabytes);
            var show = new Progress<double>(p => Progress = p);
            using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) })
                await Task.Run(() => PackageFiles.FetchAsync(http, AiFiles.EngineFiles, AiFiles.Engine, p => ((IProgress<double>)show).Report(p * part), cancel), cancel);

            Status = $"Getting the model ({Size(model.Megabytes)})…";
            await OrderAsync(new AiOrder(0, "download", model.Id), news => { if (news.Progress is { } p) ((IProgress<double>)show).Report(part + p * (1 - part)); }, cancel);
            Status = "Trying it out…";
            await OrderAsync(new AiOrder(0, "load", model.Id), _ => { }, cancel);
            var ready = File.Exists(Finished) ? File.ReadAllLines(Finished) : [];
            SafeFile.Write(Finished, Encoding.UTF8.GetBytes(string.Join('\n', ready.Append(model.Id).Distinct())));
            State = AiState.Off;
            Use(true);
        }
        catch (Exception e)
        {
            End();
            State = before;
            // What has arrived stays, and the next try goes on from there.
            if (e is OperationCanceledException) Status = "Stopped. You can go on later.";
            else
            {
                Log.Write("ai setup", e);
                Status = e is AiException ? e.Message : $"That did not work: {e.Message}";
            }
        }
    }

    public void StopDownload() => _download?.Cancel();

    /// <summary>What speaks against it on this computer, or null.</summary>
    private static string? Trouble(AiModel model)
    {
        var memory = Power.MemoryGb();
        if (memory > 0 && memory < model.Memory - 0.6) return $"This computer has {memory:0} GB of memory. AI needs {model.Memory} GB.";
        var free = new DriveInfo(Path.GetPathRoot(AiFiles.Folder)!).AvailableFreeSpace / 1e6;
        if (free < model.Megabytes * 1.3) return $"There is not enough room on the disk. AI needs {Size(model.Megabytes)}.";
        return AiFiles.HasRuntime ? null : NeedsRuntime;
    }

    public const string NeedsRuntime = "Windows is missing a part from Microsoft, the Visual C++ runtime (x64). Install it from Microsoft's page, then try again.";

    public void Use(bool on)
    {
        _settings.UseAi = on;
        if (!on) End();
        State = on && (_demo || IsInstalled) ? AiState.Ready : AiState.Off;
        Status = "";
    }

    /// <summary>Gives the room on the disk back.</summary>
    public void Remove()
    {
        Use(false);
        try { if (Directory.Exists(AiFiles.Folder)) Directory.Delete(AiFiles.Folder, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write("ai remove", e);
            Status = "Some files are still in use. Restart Ledge and try again.";
        }
    }

    public static string Size(double megabytes) => $"{megabytes / 1000:0.0} GB";

    // ---- asking

    /// <summary>Loads the model ahead of a question that is likely to come.</summary>
    public void Prepare()
    {
        if (!IsReady || _demo || _process is not null) return;
        _ = QuietlyAsync(() => OrderAsync(new AiOrder(0, "load", AiModels.Commands.Id, Asking.Instructions, Asking.WarmUp), _ => { }, CancellationToken.None));
    }

    private static async Task QuietlyAsync(Func<Task> work)
    {
        try { await work(); }
        catch (Exception e) { Log.Write("ai", e); }
    }

    /// <summary>What the user wants, or null if the model did not make sense of it.</summary>
    public async Task<Wish?> UnderstandAsync(string said, CancellationToken cancel)
    {
        if (_demo) return Asking.Read(said.Contains("anna", StringComparison.OrdinalIgnoreCase) ? "event: Call Anna @ tomorrow at 3" : "answer: This is only a demonstration.", said, DateTime.Now);
        var reply = new StringBuilder();
        await OrderAsync(new AiOrder(0, "ask", AiModels.Commands.Id, Asking.Instructions, said, 160, true), news => reply.Append(news.Text), cancel);
        return Asking.Read(reply.ToString(), said, DateTime.Now);
    }

    /// <summary>Works on a text. The words arrive one by one.</summary>
    public async Task WorkOnAsync(string instructions, string text, Action<string> hear, CancellationToken cancel)
    {
        if (_demo)
        {
            foreach (var word in "The meeting is now on Thursday at ten. Please bring the first-quarter numbers and the open questions.".Split(' '))
            {
                await Task.Delay(20, cancel);
                hear(word + " ");
            }
            return;
        }
        // About as long as the original, with some room.
        var most = Math.Clamp(text.Length / 2 + 80, 160, 2000);
        // The model would think aloud for a long time without the last word.
        await OrderAsync(new AiOrder(0, "ask", AiModels.Texts.Id, instructions, text + " /no_think", most), news => { if (news.Text is { } part) hear(part); }, cancel);
    }

    // ---- the other process

    /// <summary>The engine is a program of its own and may fail. If it has not said anything yet, it gets a second chance.</summary>
    private async Task OrderAsync(AiOrder order, Action<AiNews> hear, CancellationToken cancel)
    {
        const int tries = 3;
        for (var i = 1; ; i++)
        {
            var heard = false;
            try
            {
                await OrderOnceAsync(order, news => { heard |= news.Text is not null; hear(news); }, cancel);
                return;
            }
            catch (AiEndedException) when (i < tries && !heard) { }
        }
    }

    private async Task OrderOnceAsync(AiOrder order, Action<AiNews> hear, CancellationToken cancel)
    {
        await _one.WaitAsync(cancel);
        try
        {
            _idle.Stop();
            var process = _process ??= Begin();
            var id = ++_lastId;
            var end = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _hear = news =>
            {
                if (news.Id == -1) end.TrySetException(new AiEndedException());
                if (news.Id != id) return;
                if (news.Error == "stopped") end.TrySetCanceled();
                else if (news.Error is { } error) end.TrySetException(new AiException(error));
                else if (news.Done) end.TrySetResult();
                else hear(news);
            };
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(order with { Id = id }));
            await using (cancel.Register(() => Tell(process, new AiOrder(0, "stop"))))
                await end.Task;
        }
        catch (IOException)
        {
            End();
            throw new AiEndedException();
        }
        finally
        {
            _hear = null;
            _idle.Start();
            _one.Release();
        }
    }

    private static void Tell(Process process, AiOrder order)
    {
        try { process.StandardInput.WriteLine(JsonSerializer.Serialize(order)); }
        catch (Exception e) when (e is IOException or InvalidOperationException) { }
    }

    private Process Begin()
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = new UTF8Encoding(false),
        };
        start.ArgumentList.Add("--ai");
        start.ArgumentList.Add(AiFiles.Folder);
        var process = Process.Start(start)!;
        // Answers may take a little longer, but the rest of the computer stays quick.
        try { process.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        process.ErrorDataReceived += (_, _) => { };
        process.BeginErrorReadLine();
        _ = ListenAsync(process, Dispatcher.CurrentDispatcher);
        return process;
    }

    private async Task ListenAsync(Process process, Dispatcher dispatcher)
    {
        try
        {
            while (await process.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                // The engine may write lines of its own.
                if (!line.StartsWith('{')) continue;
                AiNews? news;
                try { news = JsonSerializer.Deserialize<AiNews>(line); }
                catch (JsonException) { continue; }
                if (news is not null) _ = dispatcher.BeginInvoke(() => { if (_process == process) _hear?.Invoke(news); });
            }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException) { }
        _ = dispatcher.BeginInvoke(() =>
        {
            if (_process != process) return;
            _process = null;
            _hear?.Invoke(new AiNews(-1));
        });
    }

    /// <summary>Gives the memory back. The next question starts it again.</summary>
    private void Rest()
    {
        if (_one.CurrentCount == 0) return;
        End();
    }

    private void End()
    {
        _idle.Stop();
        var process = _process;
        _process = null;
        if (process is null) return;
        _hear?.Invoke(new AiNews(_lastId, Error: "stopped"));
        try { process.Kill(); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        process.Dispose();
    }

    public void Dispose()
    {
        _download?.Cancel();
        End();
    }
}

internal class AiException(string message) : Exception(message);

internal sealed class AiEndedException() : AiException("The AI part ended unexpectedly. Try again.");
