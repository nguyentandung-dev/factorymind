using System.ComponentModel.DataAnnotations;
using SkiaSharp;

namespace FactoryMind.Infrastructure.Incidents;

internal static class PhotoDecoder
{
    private const int MaxBytes = 5 * 1024 * 1024;
    private static readonly SemaphoreSlim Slots = new(2);

    public static async Task<byte[]> Read(string? mediaType, Stream body, CancellationToken cancellation)
    {
        var format = mediaType?.ToLowerInvariant() switch
        {
            "image/jpeg" => SKEncodedImageFormat.Jpeg,
            "image/png" => SKEncodedImageFormat.Png,
            _ => throw new ValidationException()
        };
        using var buffer = new MemoryStream();
        var chunk = new byte[65536];
        int read;
        while ((read = await body.ReadAsync(chunk, cancellation)) > 0)
        {
            if (buffer.Length + read > MaxBytes) throw new ValidationException();
            buffer.Write(chunk, 0, read);
        }
        await Slots.WaitAsync(cancellation);
        try { return Normalize(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), format); }
        finally { Slots.Release(); }
    }

    private static byte[] Normalize(ReadOnlySpan<byte> bytes, SKEncodedImageFormat format)
    {
        if (format == SKEncodedImageFormat.Jpeg)
        {
            if (!bytes.StartsWith(new byte[] { 0xff, 0xd8, 0xff }) || !bytes.EndsWith(new byte[] { 0xff, 0xd9 }))
                throw new ValidationException();
        }
        else if (!bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
                 !bytes.EndsWith(new byte[] { 0, 0, 0, 0, 73, 69, 78, 68, 174, 66, 96, 130 }))
            throw new ValidationException();

        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data) ?? throw new ValidationException();
        var info = codec.Info;
        if (codec.EncodedFormat != format || info.Width is < 1 or > 8192 || info.Height is < 1 or > 8192 ||
            (long)info.Width * info.Height > 16_000_000 || codec.FrameCount > 1)
            throw new ValidationException();
        using var pixels = new SKBitmap(info.Width, info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        if (codec.GetPixels(pixels.Info, pixels.GetPixels()) != SKCodecResult.Success)
            throw new ValidationException();
        using var jpeg = pixels.Encode(SKEncodedImageFormat.Jpeg, 88);
        if (jpeg == null || jpeg.Size > MaxBytes) throw new ValidationException();
        return jpeg.ToArray();
    }
}
