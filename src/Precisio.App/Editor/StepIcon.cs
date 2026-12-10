using Precisio.App.Ui;
using Precisio.Core.Macros.Editing;
using Windows.Win32.Foundation;

namespace Precisio.App.Editor;

/// <summary>The line icons of the step rows, drawn in a square of side <c>size</c> centred on (cx, cy).</summary>
internal static class StepIcon
{
    public static void Paint(ref Canvas canvas, StepKind kind, float cx, float cy, float size, float stroke, Rgb ink)
    {
        float u = size / 16f; // one design pixel of the 16 px icon grid
        switch (kind)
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

            case StepKind.Key: // a keyboard
                canvas.StrokeRounded(Box(cx, cy, 7 * u, 5 * u), 1.5f * u, stroke, ink);
                for (int i = -1; i <= 1; i++)
                {
                    canvas.Line(cx + i * 3 * u, cy - 1.5f * u, cx + i * 3 * u + 0.5f * u, cy - 1.5f * u, stroke, ink);
                }

                canvas.Line(cx - 2.5f * u, cy + 1.8f * u, cx + 2.5f * u, cy + 1.8f * u, stroke, ink);
                break;

            case StepKind.HoldFor:
            case StepKind.HoldWhile: // an arrow pressing down onto a bar
                canvas.Line(cx, cy - 6 * u, cx, cy + 2 * u, stroke, ink);
                canvas.Line(cx - 3.5f * u, cy - 1.5f * u, cx, cy + 2 * u, stroke, ink);
                canvas.Line(cx + 3.5f * u, cy - 1.5f * u, cx, cy + 2 * u, stroke, ink);
                canvas.Line(cx - 5.5f * u, cy + 6 * u, cx + 5.5f * u, cy + 6 * u, stroke, ink);
                break;

            case StepKind.Click: // a mouse
                canvas.StrokeRounded(Box(cx, cy, 4.5f * u, 6.5f * u), 4.5f * u, stroke, ink);
                canvas.Line(cx, cy - 6.5f * u, cx, cy - 2.5f * u, stroke, ink);
                break;

            case StepKind.Scroll: // up and down
                canvas.Line(cx, cy - 6.5f * u, cx, cy + 6.5f * u, stroke, ink);
                canvas.Line(cx - 3 * u, cy - 3.5f * u, cx, cy - 6.5f * u, stroke, ink);
                canvas.Line(cx + 3 * u, cy - 3.5f * u, cx, cy - 6.5f * u, stroke, ink);
                canvas.Line(cx - 3 * u, cy + 3.5f * u, cx, cy + 6.5f * u, stroke, ink);
                canvas.Line(cx + 3 * u, cy + 3.5f * u, cx, cy + 6.5f * u, stroke, ink);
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

    private static RECT Box(float cx, float cy, float half) => Box(cx, cy, half, half);

    private static RECT Box(float cx, float cy, float halfWidth, float halfHeight) => new()
    {
        left = (int)MathF.Round(cx - halfWidth),
        top = (int)MathF.Round(cy - halfHeight),
        right = (int)MathF.Round(cx + halfWidth),
        bottom = (int)MathF.Round(cy + halfHeight),
    };
}
