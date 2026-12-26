using Ledge.Core;
using Ledge.Platform;

namespace Ledge.Ai;

/// <summary>
/// What AI needs and where it goes. None of it is part of Ledge or its installer: it comes when the user turns AI
/// on and goes when the user removes it.
/// </summary>
internal static class AiFiles
{
    public static string Folder => Path.Combine(AppFolders.Data, "ai");
    public static string Engine => Path.Combine(Folder, "engine");

    /// <summary>Foundry Local, as Microsoft publishes it on nuget.org. Only the parts for Windows on x64.</summary>
    public static readonly PackageFile[] EngineFiles =
    [
        new("microsoft.ai.foundry.local", "2.5.0", "lib/net9.0/Microsoft.AI.Foundry.Local.dll", 658232, "6525c2a8dd6c5cc6579256f666155fdd1e5f8cfcdf3074f8ecb46abcb7c8b0c8"),
        new("microsoft.extensions.logging", "9.0.9", "lib/net9.0/Microsoft.Extensions.Logging.dll", 52488, "a273665141e349776fcffcdb33bf55ff7baebf1885b0dc5c858f272f8b338524"),
        new("microsoft.extensions.logging.abstractions", "9.0.9", "lib/net9.0/Microsoft.Extensions.Logging.Abstractions.dll", 67344, "622cf6cafd1d5a402c12574515dfaab8ce99018a8b1d324045487ed7a5dfbb62"),
        new("microsoft.extensions.dependencyinjection", "9.0.9", "lib/net9.0/Microsoft.Extensions.DependencyInjection.dll", 93472, "407137262aee12b0dd588258f9c2bf8c91129f119896f60bd1bcd3b67f4d5916"),
        new("microsoft.extensions.dependencyinjection.abstractions", "9.0.9", "lib/net9.0/Microsoft.Extensions.DependencyInjection.Abstractions.dll", 65824, "3f733fa41c8b735cf3f7a1a49b43cd41a291bced3953bee46e2b8018be67f44c"),
        new("microsoft.extensions.options", "9.0.9", "lib/net9.0/Microsoft.Extensions.Options.dll", 66320, "022e30ae3ce6dd2d5b4526f01effae5fc34f642a1a639aa9605590986c751560"),
        new("microsoft.extensions.primitives", "9.0.9", "lib/net9.0/Microsoft.Extensions.Primitives.dll", 45344, "6bf0052e4045d89390960b32741a3f4f47050056c870ad5fe189d3dea70182ca"),
        new("microsoft.ai.foundry.local.runtime", "2.5.0", "runtimes/win-x64/native/foundry_local.dll", 15773496, "1209b36b956d2211a142256cf6c2277f9c787227475c23917950fd98463783e6"),
        new("microsoft.ml.onnxruntime", "1.32.0", "runtimes/win-x64/native/onnxruntime.dll", 20602168, "348c3d29d6995eee37e3451825eaddb7ea7400be3afda6ca2286b12bc775f042"),
        new("microsoft.ml.onnxruntime", "1.32.0", "runtimes/win-x64/native/onnxruntime_providers_shared.dll", 21816, "6caf57ac07c9cf72fb4e73c5bb0fe156f02dd60bbbd7385530c9a5654f10f950"),
        new("microsoft.ml.onnxruntimegenai.foundry", "0.20.0", "runtimes/win-x64/native/onnxruntime-genai.dll", 10316088, "67086f6dfc760725f15241ae0dfd4955f56fd64fe60bb6e62f453e2c3de89dbe"),
    ];

    /// <summary>The C++ runtime of Microsoft. Most computers have it, because many programs bring it along.</summary>
    public static bool HasRuntime => new[] { "msvcp140.dll", "msvcp140_1.dll", "msvcp140_atomic_wait.dll", "vcruntime140.dll", "vcruntime140_1.dll" }.All(f => File.Exists(Path.Combine(Environment.SystemDirectory, f)));
    public static readonly Uri RuntimePage = new("https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist");
}
