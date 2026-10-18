using System.Collections.Generic;
using System.Linq;

public static class DiceRoller
{
    private static System.Random _random = new System.Random();

    public static DiceRollResult Roll(string rollerName, bool isDM, bool visibleToPlayers, Dictionary<int, int> quantities)
    {
        var result = new DiceRollResult
        {
            rollerName = rollerName,
            isDM = isDM,
            visibleToPlayers = visibleToPlayers,
            isEmptyRoll = quantities.Count == 0 || quantities.All(q => q.Value <= 0)
        };

        if (result.isEmptyRoll)
            return result;

        foreach (var kvp in quantities)
        {
            int sides = kvp.Key;
            int count = kvp.Value;

            if (count <= 0) continue;

            int[] rolls = new int[count];
            int subtotal = 0;

            for (int i = 0; i < count; i++)
            {
                rolls[i] = _random.Next(1, sides + 1);
                subtotal += rolls[i];
            }

            result.entries.Add(new DiceRollEntry
            {
                sides = sides,
                count = count,
                results = rolls,
                subtotal = subtotal
            });

            result.total += subtotal;
        }

        return result;
    }
}