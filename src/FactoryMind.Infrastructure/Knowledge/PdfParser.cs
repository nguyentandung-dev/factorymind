using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Text.Json;
using FactoryMind.Application.Knowledge.Contracts;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace FactoryMind.Infrastructure.Knowledge;

public sealed class PdfParser : IPdfParser
{
    private static readonly SemaphoreSlim Slots = new(2);

    // Runs in a disposable child. Never log parsing exceptions or PDF content.
    public static int Extract()
    {
        try
        {
            using var input = new MemoryStream();
            Console.OpenStandardInput().CopyTo(input);
            using var pdf = PdfDocument.Open(input.ToArray(),
                new ParsingOptions { UseLenientParsing = false });
            if (pdf.IsEncrypted || pdf.NumberOfPages is < 1 or > 250) return 1;
            var pages = new string[pdf.NumberOfPages];
            int total = 0;
            for (int page = 1; page <= pages.Length; page++)
            {
                var text = ContentOrderTextExtractor.GetText(pdf.GetPage(page)).ReplaceLineEndings("\n");
                if (text.Contains('\0') || text.Length > 1_000_000 - total) return 1;
                total += text.Length;
                pages[page - 1] = text;
            }
            JsonSerializer.Serialize(Console.OpenStandardOutput(), pages);
            return 0;
        }
        catch { return 1; }
    }

    public async Task<string[]> Parse(byte[] bytes, CancellationToken token)
    {
        if (!bytes.AsSpan().StartsWith("%PDF-"u8) ||
            !System.Text.Encoding.ASCII.GetString(bytes.AsSpan(Math.Max(0, bytes.Length - 64))).TrimEnd()
                .EndsWith("%%EOF", StringComparison.Ordinal)) throw new ValidationException();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, CreateNoWindow = true,
            ArgumentList = { Path.Combine(AppContext.BaseDirectory, "FactoryMind.Api.dll"), "extract-pdf" }
        };
        start.Environment.Clear();
        if (OperatingSystem.IsWindows()) start.Environment["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot");
        start.Environment["DOTNET_GCHeapHardLimit"] = "10000000";
        start.Environment["DOTNET_gcServer"] = "0";
        if (!await Slots.WaitAsync(TimeSpan.FromSeconds(2), token)) throw new ValidationException();
        try
        {
            using var process = Process.Start(start)!;
            using var cancel = deadline.Token.Register(() => { if (!process.HasExited) process.Kill(); });
            await process.StandardInput.BaseStream.WriteAsync(bytes, deadline.Token);
            process.StandardInput.Close();
            var result = await process.StandardOutput.ReadToEndAsync(deadline.Token);
            await process.WaitForExitAsync(deadline.Token);
            if (process.ExitCode != 0) throw new ValidationException();
            return JsonSerializer.Deserialize<string[]>(result) ?? throw new ValidationException();
        }
        catch (Exception e) when (e is IOException or JsonException or OperationCanceledException)
        {
            throw new ValidationException();
        }
        finally { Slots.Release(); }
    }
}
