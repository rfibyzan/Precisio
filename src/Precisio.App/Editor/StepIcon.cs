using Precisio.App.Ui;
using Precisio.Core.Input;
using Precisio.Core.Macros;
using Precisio.Core.Macros.Editing;
using Windows.Win32.Foundation;

namespace Precisio.App.Editor;

/// <summary>
/// The line icons of the step rows. A row about keyboard keys has none: its keycaps stand in the icon's place. Drawn in a
/// square of side <c>size</c> centred on (cx, cy).
/// </summary>
internal static class StepIcon
{
    /// <summary>
    /// A mouse seen from above with <paramref name="button"/> filled in, so the row needs no words for which button it is.
    /// The side buttons have no place on it; a row shows their names instead.
    /// </summary>
    public static void PaintMouse(ref Canvas canvas, MouseButton button, float cx, float cy, float size, float stroke, Rgb ink)
    {
        float u = size / 16f;
        RECT body = MouseBody(cx, cy, u);
        float radius = (body.right - body.left) / 2f;
        float middle = (body.left + body.right) / 2f;
        if (button == MouseButton.Middle)
        {
            canvas.FillRounded(Box(middle, body.top + 5.5f * u, 2 * u, 3 * u), 2 * u, ink);
        }
        else
        {
            int split = body.top + (int)MathF.Round(7 * u);
            RECT pressed = button == MouseButton.Right
                ? new() { left = (int)middle, top = body.top, right = body.right, bottom = split }
                : new() { left = body.left, top = body.top, right = (int)MathF.Ceiling(middle), bottom = split };
            canvas.FillRoundedPart(body, radius, pressed, ink);
            canvas.Line(body.left + stroke / 2, split, body.right - stroke / 2, split, stroke, ink);
            canvas.Line(middle, body.top + stroke / 2, middle, split, stroke, ink);
        }

        canvas.StrokeRounded(body, radius, stroke, ink);
    }

    /// <summary>The icon of a step that uses neither keys nor a mouse button.</summary>
    public static void Paint(ref Canvas canvas, MacroStep step, float cx, float cy, float size, float stroke, Rgb ink)
    {
        float u = size / 16f; // one design pixel of the 16 px icon grid
        switch (StepDefaults.KindOf(step))
        {
            case StepKind.Wait: // a clock
                canvas.StrokeCircle(cx, cy, 7 * u, stroke, ink);
                canvas.Line(cx, cy, cx, cy - 4 * u, stroke, ink);
                canvas.Line(cx, cy, cx + 3 * u, cy + 1.5f * u, stroke, ink);
                break;

            case StepKind.Repeat: // a circular arrow, open at the top right
                canvas.Arc(Box(cx, cy, 6 * u), -60, 300, stroke, ink);
                float tipX = cx + 3 * u;
                float tipY = cy - 5.2f * u;
                canvas.Line(tipX, tipY, tipX + 3 * u, tipY - 0.5f * u, stroke, ink);
                canvas.Line(tipX + 3 * u, tipY - 0.5f * u, tipX + 2.5f * u, tipY - 3.5f * u, stroke, ink);
                break;

            case StepKind.Scroll: // a mouse with an arrow the way it scrolls
                RECT body = MouseBody(cx, cy, u);
                canvas.StrokeRounded(body, (body.right - body.left) / 2f, stroke, ink);
                PaintArrow(ref canvas, ((ScrollStep)step).Direction, (body.left + body.right) / 2f, (body.top + body.bottom) / 2f,
                    u, stroke, ink);
                break;

            case StepKind.Move: // a pointer
                float left = cx - 4.5f * u;
                float top = cy - 6.5f * u;
                canvas.Line(left, top, left, top + 12 * u, stroke, ink);
                canvas.Line(left, top + 12 * u, left + 3.5f * u, top + 8.5f * u, stroke, ink);
                canvas.Line(left + 3.5f * u, top + 8.5f * u, left + 8.5f * u, top + 8.5f * u, stroke, ink);
                canvas.Line(left + 8.5f * u, top + 8.5f * u, left, top, stroke, ink);
                break;

            default: // StepKind.TypeText: a "T"
                canvas.Line(cx - 5 * u, cy - 5.5f * u, cx + 5 * u, cy - 5.5f * u, stroke, ink);
                canvas.Line(cx, cy - 5.5f * u, cx, cy + 6 * u, stroke, ink);
                break;
        }
    }

    private static void PaintArrow(ref Canvas canvas, ScrollDirection direction, float cx, float cy, float u, float stroke, Rgb ink)
    {
        (float dx, float dy) = direction switch
        {
            ScrollDirection.Up => (0f, -1f),
            ScrollDirection.Left => (-1f, 0f),
            ScrollDirection.Right => (1f, 0f),
            _ => (0f, 1f),
        };
        float half = (dy == 0 ? 3 : 4) * u; // The mouse is narrower than it is tall.
        float head = 2.5f * u;
        float tipX = cx + dx * half;
        float tipY = cy + dy * half;
        canvas.Line(cx - dx * half, cy - dy * half, tipX, tipY, stroke, ink);
        canvas.Line(tipX, tipY, tipX - dx * head - dy * head, tipY - dy * head - dx * head, stroke, ink);
        canvas.Line(tipX, tipY, tipX - dx * head + dy * head, tipY - dy * head + dx * head, stroke, ink);
    }

    /// <summary>Fills the icon square a little more than the line icons, because its parts are small.</summary>
    private static RECT MouseBody(float cx, float cy, float u) => Box(cx, cy, 6 * u, 8.5f * u);

    private static RECT Box(float cx, float cy, float half) => Box(cx, cy, half, half);

    private static RECT Box(float cx, float cy, float halfWidth, float halfHeight) => new()
    {
        left = (int)MathF.Round(cx - halfWidth),
        top = (int)MathF.Round(cy - halfHeight),
        right = (int)MathF.Round(cx + halfWidth),
        bottom = (int)MathF.Round(cy + halfHeight),
    };
}
