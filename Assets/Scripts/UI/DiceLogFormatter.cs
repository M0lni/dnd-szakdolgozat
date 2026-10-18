using System.Text;

public static class DiceLogFormatter
{
    public static string Format(DiceRollResult result)
    {
        if (result == null) return "";
        // Names are user-controlled. They must not inject TMP formatting into a shared log.
        string name = (result.rollerName ?? "Player").Replace("<", "‹").Replace(">", "›");
        string prefix = result.isDM && !result.visibleToPlayers ? "<b>[DM only]</b> " : "";
        if (result.isEmptyRoll)
            return prefix + $"<b>{name} tried to roll without any dice o.O, what a dum-dum</b>";
        var sb = new StringBuilder(prefix);
        sb.Append($"{name} rolled: ");
        for (int i = 0; i < result.entries.Count; i++)
        {
            var entry = result.entries[i];
            sb.Append($"<b>{entry.count}d{entry.sides}:</b> ");
            sb.Append(string.Join(", ", entry.results)); sb.Append($" <b>= {entry.subtotal}</b>");
            if (i < result.entries.Count - 1) sb.Append("; ");
        }
        sb.Append($"; <b>the result is: {result.total}</b>");
        return sb.ToString();
    }
}
