namespace Cuebot.Webhooks;

/// <summary>A list argument that reads as "Gold, Silver" when it is put in a text. Scripts still get a list.</summary>
internal sealed class TextList(IEnumerable<string> items) : List<string>(items)
{
    public override string ToString() => string.Join(", ", this);
}
