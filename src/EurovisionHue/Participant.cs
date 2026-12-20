// Copyright (c) Martin Costello, 2025. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using SkiaSharp;

namespace MartinCostello.EurovisionHue;

internal sealed record Participant(
    string Id,
    string Name,
    string Emoji,
    IReadOnlyList<string>? AlternateNames = default) : IEquatable<Participant>
{
    public static readonly Participant Unknown = new("EUR", "Unknown", "🇪🇺");

    private const int BytesPerPixel = 4;

    private IReadOnlyList<Color>? _colors;

    public IReadOnlyList<string> Names { get; } = [Name, .. AlternateNames ?? []];

    public bool Equals(Participant? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return string.Equals(Id, other.Id, StringComparison.Ordinal);
    }

    public IReadOnlyList<Color> Colors(int count)
    {
        if (_colors is null)
        {
            var type = typeof(Participant);

            using var stream = type.Assembly.GetManifestResourceStream($"{type.Namespace}.Flags.{Id}.png");
            using var codec = SKCodec.Create(stream);

            // Decode to a known unpremultiplied RGBA layout so that the pixels can be read
            // directly from the bitmap's memory, rather than with a native call per pixel.
            var info = codec.Info
                .WithColorType(SKColorType.Rgba8888)
                .WithAlphaType(SKAlphaType.Unpremul);

            using var image = SKBitmap.Decode(codec, info);

            // Histogram of the packed RGB values to the number of pixels of that color
            var histogram = new Dictionary<int, int>();
            var totalPixels = 0;

            var pixels = image.GetPixelSpan();
            var rowBytes = image.RowBytes;
            var rowLength = image.Width * BytesPerPixel;

            // Flags mostly consist of long horizontal runs of the same color, so
            // only touch the histogram when the color changes rather than per pixel.
            var current = -1;
            var run = 0;

            for (int y = 0; y < image.Height; y++)
            {
                var row = pixels.Slice(y * rowBytes, rowLength);

                for (int x = 0; x < row.Length; x += BytesPerPixel)
                {
                    var rgb = (row[x] << 16) | (row[x + 1] << 8) | row[x + 2];

                    if (row[x + 3] < 128 || rgb == 0)
                    {
                        // Skip mostly transparent pixels and black pixels
                        continue;
                    }

                    if (rgb != current)
                    {
                        if (run > 0)
                        {
                            CollectionsMarshal.GetValueRefOrAddDefault(histogram, current, out _) += run;
                        }

                        current = rgb;
                        run = 0;
                    }

                    run++;
                    totalPixels++;
                }
            }

            if (run > 0)
            {
                CollectionsMarshal.GetValueRefOrAddDefault(histogram, current, out _) += run;
            }

            // Remove any colors that represent less than 1% of the total
            // pixels from compression artifacts or small details (like a crest).
            var threshold = totalPixels * 0.01;

            var colors = histogram
                .Where((p) => p.Value >= threshold)
                .OrderByDescending((p) => p.Value)
                .Select((p) => new Color((p.Key >> 16) & 0xFF, (p.Key >> 8) & 0xFF, p.Key & 0xFF));

            _colors = [.. colors];
        }

        return count >= _colors.Count ? _colors : [.. _colors.Take(count)];
    }

    public override int GetHashCode()
        => StringComparer.Ordinal.GetHashCode(Id);

    public override string ToString() => Name;
}
