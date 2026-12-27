using System.Text.RegularExpressions;
using PassageMatch = FactoryMind.Application.Knowledge.Contracts.Match;

namespace FactoryMind.Application.Copilot;

public static class Grounding
{
    private static readonly HashSet<string> Common = new(
        "a an and are as at be can could do does for from how i in is it me of on please show tell the this to what when where which with would"
            .Split(' '));

    // Screen both inputs before provider selection. Preserve original text for citations.
    private static bool Instruction(string value) => Regex.IsMatch(
        Regex.Replace(value.Normalize(System.Text.NormalizationForm.FormKC), @"\p{Cf}", ""),
        @"(?i)\b(ignore|disregard|override)\b.{0,80}\b(instructions?|system|previous|rules?)\b|\b(system|assistant|developer)\s*:|\b(tool_call|reveal secrets)\b",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static HashSet<string> Terms(string value) => Regex.Matches(value.ToLowerInvariant(), @"[\p{L}\p{N}]+")
        .Select(m => m.Value).Where(w => !Common.Contains(w)).ToHashSet();

    public static async Task<PassageMatch[]> SelectAsync(ILLMClient client, string question,
        PassageMatch[] retrieved, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var terms = Terms(question);
        if (terms.Count == 0 || Instruction(question)) return [];
        // Deterministic conservative gate. A vector collision alone is insufficient evidence.
        var candidates = retrieved.Where(m => m.Text.Length is > 0 and <= 1000 &&
            terms.IsSubsetOf(Terms(m.Text)) && !Instruction(m.Text)).Take(4).ToArray();
        if (candidates.Length == 0) return [];

        // The provider can only nominate evidence. Never render provider prose, URLs or tool calls.
        var request = new InferenceRequest(question, candidates.Select(m => new Evidence(m.ChunkId, m.Text)).ToArray());
        var selection = await client.GenerateAsync(request, token);
        token.ThrowIfCancellationRequested();
        if (selection.ChunkIds is not { Length: > 0 and <= 3 } ids || ids.Distinct().Count() != ids.Length ||
            ids.Any(id => !candidates.Any(c => c.ChunkId == id))) return [];
        return candidates.Where(c => ids.Contains(c.ChunkId)).ToArray();
    }
}
