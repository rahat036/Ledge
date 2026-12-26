using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ledge.Core;
using Microsoft.AI.Foundry.Local;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ledge.Ai;

/// <summary>What Ledge asks of the AI process, one line of JSON each.</summary>
internal sealed record AiOrder(int Id, string Do, string Model = "", string System = "", string User = "", int Most = 0, bool Keep = false);

/// <summary>What comes back. The last one for an order has <see cref="Done"/> or <see cref="Error"/>.</summary>
internal sealed record AiNews(int Id, string? Text = null, double? Progress = null, bool Done = false, string? Error = null);

/// <summary>
/// Runs in a process of its own, started by <see cref="AiClient"/>. It reads orders from its input and writes news to
/// its output. When Ledge ends, the input ends, and so does this.
/// </summary>
internal static class AiHost
{
    public static int Run(string folder)
    {
        var engine = Path.Combine(folder, "engine");
        // The files that were fetched, checked once more, because this is where they become code.
        foreach (var file in AiFiles.EngineFiles)
            if (!PackageFiles.IsRight(file, engine)) return 2;
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            var path = Path.Combine(engine, name.Name + ".dll");
            return AiFiles.EngineFiles.Any(f => f.Name == name.Name + ".dll") ? context.LoadFromAssemblyPath(path) : null;
        };
        // Its parts look for each other in the folder of the program first, where they are not.
        Platform.Native.SetDllDirectory(engine);
        return WorkAsync(folder).GetAwaiter().GetResult();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<int> WorkAsync(string folder)
    {
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        await using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        var writing = new Lock();
        void Tell(AiNews news)
        {
            lock (writing) output.WriteLine(JsonSerializer.Serialize(news));
        }

        using var worker = new Worker(folder);
        CancellationTokenSource? running = null;
        var last = Task.CompletedTask;
        while (await input.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            if (JsonSerializer.Deserialize<AiOrder>(line) is not { } order) continue;
            // One thing at a time: whatever was asked before is no longer wanted.
            if (running is not null) await running.CancelAsync().ConfigureAwait(false);
            await last.ConfigureAwait(false);
            if (order.Do == "stop") continue;
            running = new CancellationTokenSource();
            var cancel = running.Token;
            last = Task.Run(async () =>
            {
                try
                {
                    await worker.DoAsync(order, Tell, cancel).ConfigureAwait(false);
                    Tell(new AiNews(order.Id, Done: true));
                }
                catch (OperationCanceledException) { Tell(new AiNews(order.Id, Error: "stopped")); }
                catch (Exception e) { Tell(new AiNews(order.Id, Error: $"{e.GetType().Name}: {e.Message}")); }
            }, CancellationToken.None);
        }
        return 0;
    }

    private sealed class Worker(string folder) : IDisposable
    {
        private IModel? _model;
        private ChatSession? _kept;
        private string _keptFor = "", _id = "";

        public async Task DoAsync(AiOrder order, Action<AiNews> tell, CancellationToken cancel)
        {
            var model = await FindAsync(order.Model, order.Do == "download", cancel).ConfigureAwait(false);
            switch (order.Do)
            {
                case "download":
                    await model.DownloadAsync(percent => tell(new AiNews(order.Id, Progress: percent / 100)), cancel).ConfigureAwait(false);
                    break;
                case "load":
                    await model.LoadAsync(cancel).ConfigureAwait(false);
                    if (order.System.Length > 0) await KeepAsync(model, order.System, order.User, cancel).ConfigureAwait(false);
                    break;
                case "ask":
                    await model.LoadAsync(cancel).ConfigureAwait(false);
                    if (order.Keep)
                    {
                        if (_kept is null || _keptFor != order.System) await KeepAsync(model, order.System, Asking.WarmUp, cancel).ConfigureAwait(false);
                        try { await AskAsync(_kept!, null, order, tell, cancel).ConfigureAwait(false); }
                        finally { Rewind(); }
                    }
                    else
                    {
                        using var session = new ChatSession(model);
                        await AskAsync(session, order.System, order, tell, cancel).ConfigureAwait(false);
                    }
                    break;
            }
        }

        /// <summary>
        /// Reading the instructions takes most of the time. This does it once, and every question goes on from there
        /// without knowing of the ones before it.
        /// </summary>
        private async Task KeepAsync(IModel model, string system, string first, CancellationToken cancel)
        {
            _kept?.Dispose();
            (_kept, _keptFor) = (null, system);
            var session = new ChatSession(model);
            try { await AskAsync(session, system, new AiOrder(0, "ask", User: first, Most: 24), _ => { }, cancel).ConfigureAwait(false); }
            catch
            {
                session.Dispose();
                throw;
            }
            _kept = session;
        }

        private void Rewind()
        {
            try
            {
                while (_kept is { TurnCount: > 1 } kept) kept.UndoTurns(kept.TurnCount - 1);
            }
            catch (Exception)
            {
                // Then it reads the instructions again next time.
                _kept?.Dispose();
                _kept = null;
            }
        }

        private static async Task AskAsync(ChatSession session, string? system, AiOrder order, Action<AiNews> tell, CancellationToken cancel)
        {
            session.SetStreaming(true);
            using var request = new Request();
            if (system is not null) request.AddItem(MessageItem.System(system));
            request.AddItem(MessageItem.User(order.User));
            // The likeliest answer each time, not a lively one.
            request.SetOptions(new RequestOptions { Search = new SearchOptions { DoSample = false, MaxOutputTokens = order.Most } });
            await using var answer = session.ProcessStreamingRequestAsync(request, cancel);
            await foreach (var item in answer.WithCancellation(cancel).ConfigureAwait(false))
                foreach (var part in item is MessageItem message ? message.Parts : [item])
                    if (part is TextItem { Type: TextItemType.Default, Text.Length: > 0 } text) tell(new AiNews(order.Id, Text: text.Text));
            using var end = await answer.FinalResponse.ConfigureAwait(false);
        }

        private async Task<IModel> FindAsync(string id, bool online, CancellationToken cancel)
        {
            if (_model is not null && _id == id && !online) return _model;
            // Only one at a time, or the memory of both would be needed.
            if (_model is { } other)
            {
                _kept?.Dispose();
                (_kept, _model) = (null, null);
                await other.UnloadAsync(cancel).ConfigureAwait(false);
            }
            if (!FoundryLocalManager.IsInitialized)
                await FoundryLocalManager.CreateAsync(new Configuration { AppName = "Ledge", AppDataDir = folder, DisableNonessentialTelemetry = true }, NullLogger.Instance, cancel).ConfigureAwait(false);
            // Microsoft's list is on the internet and only needed for the download. After that the model is opened from
            // the disk, so nobody is asked, and it works without a connection.
            if (online)
            {
                var catalog = await FoundryLocalManager.Instance.GetCatalogAsync(cancel).ConfigureAwait(false);
                return await catalog.GetModelVariantAsync(id, cancel).ConfigureAwait(false) ?? throw new InvalidOperationException("The model is not in Microsoft's list any more");
            }
            var where = FolderOf(id);
            Limit(where, LengthOf(id));
            var mine = await FoundryLocalManager.Instance.GetCatalogAsync(CatalogType.Local).ConfigureAwait(false);
            _model = await mine.GetModelVariantAsync(LocalName(id), cancel).ConfigureAwait(false)
                ?? await mine.RegisterModelAsync(where, LocalName(id), About(id)).ConfigureAwait(false);
            _id = id;
            return _model;
        }

        private static string LocalName(string id) => "ledge-" + id;

        private string FolderOf(string id)
            => Directory.EnumerateFiles(Path.Combine(folder, "cache"), "genai_config.json", SearchOption.AllDirectories).Select(f => Path.GetDirectoryName(f)!)
                .FirstOrDefault(f => f.Contains(id.Replace(':', '-'), StringComparison.OrdinalIgnoreCase)) ?? throw new FileNotFoundException("The model is not on this computer. Delete it in the settings and download it again.");

        private static ModelInfoBuilder About(string id) => new ModelInfoBuilder()
            .SetStringProperty(ModelInfoPropertyKeys.Task, "chat-completion")
            .SetStringProperty(ModelInfoPropertyKeys.DisplayName, id)
            .SetStringProperty(ModelInfoPropertyKeys.DeviceType, "CPU")
            .SetStringProperty(ModelInfoPropertyKeys.ExecutionProvider, "CPUExecutionProvider")
            .SetStringProperty("reasoning_start", "<think>")
            .SetStringProperty("reasoning_end", "</think>")
            .SetIntProperty(ModelInfoPropertyKeys.ContextLength, LengthOf(id));

        /// <summary>Question and answer together, in tokens. No more than Ledge ever asks for, because the engine reserves memory for all of it.</summary>
        private static int LengthOf(string id) => id == AiModels.Texts.Id ? 6144 : 2048;

        /// <summary>The model comes with settings for very long texts, which would take several GB.</summary>
        private static void Limit(string where, int length)
        {
            var path = Path.Combine(where, "genai_config.json");
            var settings = JsonNode.Parse(File.ReadAllText(path))!;
            if ((int?)settings["search"]?["max_length"] == length) return;
            settings["search"]!["max_length"] = length;
            settings["model"]!["context_length"] = length;
            SafeFile.Write(path, Encoding.UTF8.GetBytes(settings.ToJsonString(new JsonSerializerOptions { WriteIndented = true })));
        }

        public void Dispose()
        {
            _kept?.Dispose();
            if (FoundryLocalManager.IsInitialized) FoundryLocalManager.Instance.Dispose();
        }
    }
}
