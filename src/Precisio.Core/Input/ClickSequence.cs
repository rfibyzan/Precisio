namespace Precisio.Core.Input;

public static class ClickSequence
{
    public static IReadOnlyList<InputAction> Build(MouseButton button, int clickCount, NormalizedPoint? at)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(clickCount, 1);

        var actions = new List<InputAction>(1 + clickCount * 2);
        if (at is { } position)
        {
            actions.Add(new MoveTo(position));
        }

        for (int i = 0; i < clickCount; i++)
        {
            actions.Add(new Press(button));
            actions.Add(new Release(button));
        }

        return actions;
    }
}
