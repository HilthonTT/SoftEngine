using System.Globalization;

namespace SoftEngine.Core.Gizmos;

/// <summary>A number typed while a tool runs, standing in for the cursor.</summary>
public sealed class TypedNumber
{
    public string Text { get; private set; } = string.Empty;

    /// <summary>What it comes to; null while nothing, or nothing whole, has been typed.</summary>
    public float? Value =>
        float.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && float.IsFinite(number)
            ? number
            : null;

    /// <summary>Takes a digit, a point or comma, or a minus, which turns the number round wherever it is typed.</summary>
    public bool Type(char character)
    {
        if (character == '-')
        {
            Text = Text.StartsWith('-') ? Text[1..] : "-" + Text;
            return true;
        }

        if (character is '.' or ',' && !Text.Contains('.'))
        {
            Text += '.';
            return true;
        }

        if (!char.IsAsciiDigit(character))
        {
            return false;
        }

        Text += character;
        return true;
    }

    public void Backspace()
    {
        if (Text.Length > 0)
        {
            Text = Text[..^1];
        }
    }

    public void Clear() => Text = string.Empty;
}
