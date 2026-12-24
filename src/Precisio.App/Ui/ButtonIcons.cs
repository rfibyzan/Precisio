using Windows.Win32.Foundation;

namespace Precisio.App.Ui;

/// <summary>The icon before a button's label.</summary>
internal enum ButtonIcon
{
    None,

    /// <summary>A mouse pointer: the Auto Clicker tab.</summary>
    Pointer,

    /// <summary>A list of steps: the Macro tab.</summary>
    Steps,
    Play,
    Record,
    Stop,
}

/// <summary>Draws the <see cref="ButtonIcon"/>s. Lengths are 96-DPI pixels times <c>u</c>.</summary>
internal static class ButtonIcons
{
    /// <summary>The width of <paramref name="icon"/> in 96-DPI pixels.</summary>
    public static int Width(ButtonIcon icon) => icon switch
    {
        ButtonIcon.None => 0,
        ButtonIcon.Pointer or ButtonIcon.Play => 9,
        ButtonIcon.Steps => 12,
        _ => 10,
    };

    /// <summary>Paints <paramref name="icon"/> from <paramref name="left"/> on, centred on <paramref name="middle"/>.</summary>
    public static void Paint(ref Canvas canvas, ButtonIcon icon, float left, float middle, uint dpi, Rgb ink)
    {
        float u = dpi / 96f;
        float stroke = Math.Max(1.25f, 1.5f * u);
        switch (icon)
        {
            case ButtonIcon.Pointer:
                PaintPointer(ref canvas, left + stroke / 2, middle - 6 * u, u, stroke, ink);
                break;

            case ButtonIcon.Steps:
                for (int line = -1; line <= 1; line++)
                {
                    float y = middle + line * 4.5f * u;
                    canvas.FillCircle(left + u, y, u, ink);
                    canvas.Line(left + 4.5f * u, y, left + 11.5f * u, y, stroke, ink);
                }

                break;

            case ButtonIcon.Play:
                float soft = 0.75f * u;
                canvas.FillTriangle(left + soft, middle - 5.5f * u + soft, left + 9 * u - soft, middle, left + soft,
                    middle + 5.5f * u - soft, soft, ink);
                break;

            case ButtonIcon.Record:
                canvas.FillCircle(left + 5 * u, middle, 5 * u, ink);
                break;

            case ButtonIcon.Stop:
                int side = (int)MathF.Round(10 * u);
                int top = (int)MathF.Round(middle - side / 2f);
                var square = new RECT { left = (int)left, top = top, right = (int)left + side, bottom = top + side };
                canvas.FillRounded(square, 2 * u, ink);
                break;
        }
    }

    /// <summary>A mouse pointer 8.5 by 12, its tip at the top left.</summary>
    public static void PaintPointer(ref Canvas canvas, float left, float top, float u, float stroke, Rgb ink)
    {
        canvas.Line(left, top, left, top + 12 * u, stroke, ink);
        canvas.Line(left, top + 12 * u, left + 3.5f * u, top + 8.5f * u, stroke, ink);
        canvas.Line(left + 3.5f * u, top + 8.5f * u, left + 8.5f * u, top + 8.5f * u, stroke, ink);
        canvas.Line(left + 8.5f * u, top + 8.5f * u, left, top, stroke, ink);
    }
}
