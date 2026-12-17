using System.Globalization;
using GigGate.Api.Domain;
using GigGate.Api.Infrastructure;
using QRCoder;
using SkiaSharp;
using ZXing;
using ZXing.Common;

namespace GigGate.Api.Application;

public sealed record TicketImageData(
    Guid TicketId,
    Guid EventId,
    string EventName,
    string Venue,
    string TierName,
    long PriceCents,
    long OrderAmountCents,
    TicketStatus Status,
    string? CoverImageUrl);

public sealed class TicketImageRenderer(IConfiguration configuration, QrTicketSigner signer)
{
    private const int Width = 1160;
    private const int Height = 424;
    private const int MainWidth = 848;
    private const string DefaultAccent = "#3987ff";

    public byte[] Render(TicketImageData ticket)
    {
        using var bitmap = new SKBitmap(Width, Height);
        using var canvas = new SKCanvas(bitmap);

        var accent = SKColor.Parse(DefaultAccent);

        using var cover = LoadCover(ticket.CoverImageUrl);
        if (cover is not null)
        {
            canvas.DrawColor(SKColors.Black);
            DrawCover(canvas, cover);
            accent = GetAccent(cover);
        }
        else
        {
            using var background = new SKPaint
            {
                Shader = SKShader.CreateLinearGradient(
                    new SKPoint(0, 0),
                    new SKPoint(Width, Height),
                    new[]
                    {
                        new SKColor(16, 43, 82),
                        new SKColor(7, 16, 31)
                    },
                    null,
                    SKShaderTileMode.Clamp)
            };
            canvas.DrawRect(0, 0, Width, Height, background);
        }

        DrawOverlay(canvas);
        DrawMainTicket(canvas, ticket, accent);
        DrawStub(canvas, ticket);

        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }

    private SKBitmap? LoadCover(string? coverImageUrl)
    {
        if (string.IsNullOrWhiteSpace(coverImageUrl))
            return null;

        var fileName = Path.GetFileName(coverImageUrl);
        var extension = Path.GetExtension(fileName).ToLowerInvariant();

        if (fileName != Path.GetFileName(coverImageUrl) ||
            !Guid.TryParseExact(Path.GetFileNameWithoutExtension(fileName), "N", out _) ||
            extension is not (".jpg" or ".jpeg" or ".png" or ".webp"))
            return null;

        var root = configuration["GigGate:UploadsPath"]
            ?? Path.Combine(AppContext.BaseDirectory, "uploads");

        var path = Path.Combine(root, fileName);
        return File.Exists(path) ? SKBitmap.Decode(path) : null;
    }

    private static void DrawCover(SKCanvas canvas, SKBitmap cover)
    {
        var scale = Math.Max(
            (float)Width / cover.Width,
            (float)Height / cover.Height);

        var sourceWidth = Width / scale;
        var sourceHeight = Height / scale;

        var source = new SKRect(
            (cover.Width - sourceWidth) / 2,
            (cover.Height - sourceHeight) / 2,
            (cover.Width + sourceWidth) / 2,
            (cover.Height + sourceHeight) / 2);

        using var paint = new SKPaint { FilterQuality = SKFilterQuality.High };
        canvas.DrawBitmap(
            cover,
            source,
            new SKRect(0, 0, Width, Height),
            paint);
    }

    private static SKColor GetAccent(SKBitmap bitmap)
    {
        long red = 0, green = 0, blue = 0;
        var count = 0;

        for (var y = 0; y < bitmap.Height; y += Math.Max(1, bitmap.Height / 32))
        {
            for (var x = 0; x < bitmap.Width; x += Math.Max(1, bitmap.Width / 32))
            {
                var pixel = bitmap.GetPixel(x, y);
                var maximum = Math.Max(pixel.Red, Math.Max(pixel.Green, pixel.Blue));
                var minimum = Math.Min(pixel.Red, Math.Min(pixel.Green, pixel.Blue));
                var saturation = maximum == 0 ? 0 : (maximum - minimum) / (float)maximum;

                if (saturation > 0.25f && maximum > 45 && maximum < 245)
                {
                    red += pixel.Red;
                    green += pixel.Green;
                    blue += pixel.Blue;
                    count++;
                }
            }
        }

        return count == 0
            ? SKColor.Parse(DefaultAccent)
            : new SKColor(
                (byte)(red / count),
                (byte)(green / count),
                (byte)(blue / count));
    }

    private static void DrawOverlay(SKCanvas canvas)
    {
        using var paint = new SKPaint
        {
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, 0),
                new SKPoint(Width, 0),
                new[]
                {
                    new SKColor(4, 8, 18, 190),
                    new SKColor(4, 8, 18, 102),
                    new SKColor(4, 8, 18, 148)
                },
                new[] { 0f, 0.62f, 1f },
                SKShaderTileMode.Clamp)
        };

        canvas.DrawRect(0, 0, Width, Height, paint);
    }

    private static void DrawMainTicket(
        SKCanvas canvas,
        TicketImageData ticket,
        SKColor accent)
    {
        using var white = new SKPaint
        {
            Color = SKColors.White,
            IsAntialias = true
        };

        using var muted = new SKPaint
        {
            Color = new SKColor(220, 231, 249, 205),
            IsAntialias = true
        };

        using var brandFont = Typeface(26, true);
        using var labelFont = Typeface(19, true);
        using var headingFont = Typeface(43, true);
        using var venueFont = Typeface(25, false);
        using var factFont = Typeface(24, true);
        using var referenceFont = Typeface(21, true);

        using (var mark = new SKPaint { Color = accent, IsAntialias = true })
            canvas.DrawRoundRect(new SKRect(36, 34, 84, 82), 14, 14, mark);

        DrawText(canvas, "G", 51, 68, Typeface(31, true), SKColors.White);
        DrawText(canvas, "GIGGATE", 98, 65, brandFont, SKColors.White);

        var status = ticket.Status.ToString().ToUpperInvariant();
        var statusWidth = Math.Max(112, status.Length * 13 + 30);
        var statusRect = new SKRect(
            MainWidth - statusWidth - 28,
            37,
            MainWidth - 28,
            75);

        using (var statusBorder = new SKPaint
        {
            Color = new SKColor(255, 255, 255, 110),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2,
            IsAntialias = true
        })
        using (var statusFill = new SKPaint
        {
            Color = new SKColor(4, 8, 18, 115),
            IsAntialias = true
        })
        {
            canvas.DrawRoundRect(statusRect, 19, 19, statusFill);
            canvas.DrawRoundRect(statusRect, 19, 19, statusBorder);
        }

        DrawText(canvas, status, statusRect.Left + 14, 62,
            Typeface(17, true), new SKColor(167, 243, 208));

        DrawText(canvas, "YOUR EVENT PASS", 38, 147, labelFont,
            new SKColor(220, 231, 249, 205));

        DrawFittedText(
            canvas,
            ticket.EventName,
            38,
            205,
            760,
            headingFont,
            SKColors.White);

        DrawFittedText(
            canvas,
            ticket.Venue,
            38,
            244,
            760,
            venueFont,
            new SKColor(235, 241, 252, 225));

        using (var divider = new SKPaint
        {
            Color = new SKColor(255, 255, 255, 56),
            StrokeWidth = 2
        })
            canvas.DrawLine(38, 276, MainWidth - 28, 276, divider);

        var facts = new[]
        {
            ("TICKET", ticket.TierName, 38f, 195f),
            ("PRICE", Money(ticket.PriceCents), 258f, 145f),
            ("ORDER TOTAL", Money(ticket.OrderAmountCents), 425f, 170f),
            ("REFERENCE", TicketReference(ticket.TicketId), 620f, 210f)
        };

        foreach (var fact in facts)
        {
            DrawText(canvas, fact.Item1, fact.Item3, 311, labelFont,
                new SKColor(220, 231, 249, 185));

            var font = fact.Item1 == "REFERENCE" ? referenceFont : factFont;
            DrawFittedText(
                canvas,
                fact.Item2,
                fact.Item3,
                351,
                fact.Item4,
                font,
                SKColors.White);
        }
    }

    private void DrawStub(SKCanvas canvas, TicketImageData ticket)
    {
        using (var background = new SKPaint
        {
            Color = new SKColor(4, 8, 18, 100)
        })
            canvas.DrawRect(MainWidth, 0, Width - MainWidth, Height, background);

        using (var perforation = new SKPaint
        {
            Color = new SKColor(255, 255, 255, 110),
            StrokeWidth = 3,
            PathEffect = SKPathEffect.CreateDash(new[] { 9f, 8f }, 0)
        })
            canvas.DrawLine(MainWidth, 0, MainWidth, Height, perforation);

        var reference = TicketReference(ticket.TicketId);
        var payload = signer.Sign(ticket.TicketId, ticket.EventId);

        using var generator = new QRCodeGenerator();
        using var qrData = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var qrBytes = new PngByteQRCode(qrData).GetGraphic(8);

        using var qrBitmap = SKBitmap.Decode(qrBytes);
        if (qrBitmap is not null)
        {
            using var qrBackground = new SKPaint { Color = SKColors.White };
            canvas.DrawRoundRect(new SKRect(914, 28, 1102, 216), 9, 9, qrBackground);
            canvas.DrawBitmap(qrBitmap, new SKRect(922, 36, 1094, 208));
        }

        DrawText(canvas, "SCAN FOR ENTRY", 935, 244,
            Typeface(18, true), new SKColor(226, 232, 240));

        DrawBarcode(canvas, reference);
    }

    private static void DrawBarcode(SKCanvas canvas, string reference)
    {
        var writer = new BarcodeWriterPixelData
        {
            Format = BarcodeFormat.CODE_128,
            Options = new EncodingOptions
            {
                Width = 270,
                Height = 70,
                Margin = 0,
                PureBarcode = true
            }
        };

        var data = writer.Write(reference);
        using var barcode = new SKBitmap(data.Width, data.Height);

        for (var y = 0; y < data.Height; y++)
        {
            for (var x = 0; x < data.Width; x++)
            {
                var value = data.Pixels[(y * data.Width + x) * 4];
                barcode.SetPixel(x, y, value < 128 ? SKColors.Black : SKColors.White);
            }
        }

        using var background = new SKPaint { Color = SKColors.White };
        canvas.DrawRoundRect(new SKRect(871, 285, 1135, 382), 7, 7, background);
        canvas.DrawBitmap(barcode, new SKRect(880, 298, 1126, 369));
    }

    private static string TicketReference(Guid ticketId) =>
        $"GG-{ticketId.ToString("N")[..12].ToUpperInvariant()}";

    private static string Money(long cents) =>
        $"R{(cents / 100m).ToString("N2", CultureInfo.GetCultureInfo("en-ZA"))}";

    private static SKFont Typeface(float size, bool bold)
    {
        var face = SKTypeface.FromFamilyName(
            "Arial",
            bold ? SKFontStyle.Bold : SKFontStyle.Normal);

        return new SKFont(face, size);
    }

    private static void DrawText(
        SKCanvas canvas,
        string value,
        float x,
        float y,
        SKFont typeface,
        SKColor color)
    {
        using var paint = new SKPaint
        {
            Color = color,
            IsAntialias = true
        };
        canvas.DrawText(value, new SKPoint(x, y), SKTextAlign.Left, typeface, paint);
    }

    private static void DrawFittedText(
        SKCanvas canvas,
        string value,
        float x,
        float y,
        float maxWidth,
        SKFont typeface,
        SKColor color)
    {
        using var paint = new SKPaint
        {
            Color = color,
            IsAntialias = true
        };

        var fitted = value ?? string.Empty;
        while (fitted.Length > 1 && typeface.MeasureText(fitted) > maxWidth)
            fitted = fitted[..^1];

        if (fitted.Length < value.Length && fitted.Length > 3)
            fitted = fitted[..^3] + "...";

        canvas.DrawText(fitted, new SKPoint(x, y), SKTextAlign.Left, typeface, paint);
    }
}
