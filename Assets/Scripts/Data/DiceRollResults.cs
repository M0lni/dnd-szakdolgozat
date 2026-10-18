using System;
using System.Collections.Generic;

[Serializable]
public struct DiceRollEntry
{
    public int sides;
    public int count;
    public int[] results;
    public int subtotal;
}

[Serializable]
public class DiceRollResult
{
    public string rollerName;
    public bool isDM;
    public bool visibleToPlayers;
    public List<DiceRollEntry> entries = new List<DiceRollEntry>();
    public int total;
    public bool isEmptyRoll;
}