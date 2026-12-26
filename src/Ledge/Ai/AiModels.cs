namespace Ledge.Ai;

/// <summary>
/// Two small models, each for what it does well. Both were tried with real sentences: the first understands commands
/// quickly but changes facts in longer texts; the second is slower and keeps amounts and dates.
/// </summary>
internal static class AiModels
{
    public static readonly AiModel Commands = new("Qwen 2.5 1.5B", "qwen2.5-1.5b-instruct-generic-cpu:4", 1843, 8);
    public static readonly AiModel Texts = new("Qwen 3 1.7B", "qwen3-1.7b-generic-cpu:2", 1355, 8);
}
