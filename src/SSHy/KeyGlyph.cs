using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SSHy;

// A 5x5 mirrored pattern drawn from the key's SHA256 fingerprint, so each key is recognisable at a glance.
// Same idea as ssh-keygen's randomart, sized for a list row.
public class KeyGlyph : Control
{
    public static readonly StyledProperty<string?> FingerprintProperty =
        AvaloniaProperty.Register<KeyGlyph, string?>(nameof(Fingerprint));

    static KeyGlyph() => AffectsRender<KeyGlyph>(FingerprintProperty);

    public string? Fingerprint
    {
        get => GetValue(FingerprintProperty);
        set => SetValue(FingerprintProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var bytes = Decode(Fingerprint);
        if (bytes.Length < 3)
            return;

        var hue = bytes[0] * 360.0 / 256;
        var ink = new HslColor(1, hue, 0.55, 0.55).ToRgb();
        var size = Math.Min(Bounds.Width, Bounds.Height);
        context.DrawRectangle(new SolidColorBrush(ink, 0.16), null, new Rect(0, 0, size, size), size * 0.22, size * 0.22);

        var pad = size * 0.2;
        var cell = (size - 2 * pad) / 5;
        var brush = new SolidColorBrush(ink);
        for (var i = 0; i < 15; i++)
        {
            if ((bytes[1 + i / 8] >> (i % 8) & 1) == 0)
                continue;
            int col = i / 5, row = i % 5;
            foreach (var c in col == 2 ? [2] : new[] { col, 4 - col })
                context.FillRectangle(brush, new Rect(pad + c * cell, pad + row * cell, cell, cell), (float)(cell * 0.25));
        }
    }

    static byte[] Decode(string? fingerprint)
    {
        if (fingerprint is null || !fingerprint.StartsWith("SHA256:"))
            return [];
        var b64 = fingerprint[7..];
        b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
        try { return Convert.FromBase64String(b64); }
        catch (FormatException) { return []; }
    }
}
