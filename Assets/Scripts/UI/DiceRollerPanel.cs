using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DnD.Multiplayer;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;

public class DiceRollerPanel : MonoBehaviour
{
    [Header("Dice")]
    public int[] diceSides = new int[] { 4, 6, 8, 10, 12, 20 };
    [Header("UI references")]
    public Button[] plusButtons;
    public Button[] minusButtons;
    public TextMeshProUGUI[] quantityTexts;
    public Button rollButton;
    public TextMeshProUGUI totalText;
    public Toggle showDMRollsToggle;
    [Header("Offline identity (online identity comes from the session)")]
    public bool isDM = false;
    public string rollerName = "Player1";
    public DiceLogPanel diceLogPanel;
    private readonly Dictionary<int, int> quantities = new Dictionary<int, int>();
    private readonly List<KeyValuePair<Button, UnityAction>> listeners = new List<KeyValuePair<Button, UnityAction>>();
    private DnDFusionBattleDice network;
    private bool sharedSession, available = true;
    public DnDFusionBattleDice Network => network;

    private void Start()
    {
        if (diceLogPanel == null) diceLogPanel = FindFirstObjectByType<DiceLogPanel>(FindObjectsInactive.Include);
        for (int i = 0; i < diceSides.Length; i++)
        {
            int sides = diceSides[i]; quantities[sides] = 0;
            Bind(At(plusButtons, i), () => OnPlusClicked(sides));
            Bind(At(minusButtons, i), () => OnMinusClicked(sides));
        }
        Bind(rollButton, OnRollClicked);
        ApplySharedRole(isDM, rollerName);
        if (showDMRollsToggle != null) showDMRollsToggle.SetIsOnWithoutNotify(false);
        sharedSession = DnDFusionSession.Current != null && DnDFusionSession.Current.Connected;
        if (sharedSession)
        {
            network = GetComponent<DnDFusionBattleDice>();
            if (network == null) network = gameObject.AddComponent<DnDFusionBattleDice>();
            SetSharedAvailability(false);
        }
        UpdateUI();
    }
    private static T At<T>(T[] values, int index) where T : class => values != null && index < values.Length ? values[index] : null;
    private void Bind(Button button, UnityAction action)
    {
        if (button == null) return;
        button.onClick.AddListener(action); listeners.Add(new KeyValuePair<Button, UnityAction>(button, action));
    }
    private void OnPlusClicked(int sides)
    {
        if (!available) return;
        if (quantities.Values.Sum() >= BattleDiceAuthority.MaximumDice)
        { Report("Roll at most 100 dice at once."); return; }
        quantities[sides]++; UpdateUI();
    }
    private void OnMinusClicked(int sides)
    {
        if (!available || quantities[sides] <= 0) return;
        quantities[sides]--; UpdateUI();
    }
    private void OnRollClicked()
    {
        // Check before BOTH the local roller and the network adapter. No log entry,
        // request, sequence increment, cooldown or exception is created for this click.
        if (!quantities.Values.Any(count => count > 0))
        { Report("Select at least one die before rolling.", false); return; }
        if (sharedSession)
        {
            if (network == null) { Report("Waiting for shared dice controls."); return; }
            if (!diceSides.SequenceEqual(BattleDiceAuthority.Sides))
            { Report("Shared dice require d4, d6, d8, d10, d12 and d20 in that order."); return; }
            network.RequestRoll(diceSides.Select(side => quantities[side]).ToArray(), showDMRollsToggle?.isOn ?? false);
            SetSharedAvailability(network.CanRoll);
            return;
        }
        var result = DiceRoller.Roll(rollerName, isDM, !isDM || (showDMRollsToggle?.isOn ?? false), quantities);
        diceLogPanel?.AddEntry(DiceLogFormatter.Format(result)); CompleteSharedRoll(result);
    }
    public void ApplySharedRole(bool dm, string name)
    {
        isDM = dm; rollerName = name;
        if (showDMRollsToggle == null) return;
        showDMRollsToggle.gameObject.SetActive(dm);
        var caption = showDMRollsToggle.GetComponentInChildren<TMP_Text>(true);
        if (caption != null) caption.text = "Show rolls to players";
    }
    public void SetSharedAvailability(bool value)
    {
        if (available == value) return;
        available = value; UpdateUI();
    }
    public void ShowSharedTotal(DiceRollResult result)
    { if (totalText != null && result != null) totalText.text = result.total.ToString(CultureInfo.InvariantCulture); }
    public void CompleteSharedRoll(DiceRollResult result)
    {
        ShowSharedTotal(result);
        foreach (int side in diceSides) quantities[side] = 0;
        UpdateUI();
    }
    private void UpdateUI()
    {
        if (rollButton != null) rollButton.interactable = available;
        if (showDMRollsToggle != null) showDMRollsToggle.interactable = available;
        for (int i = 0; i < diceSides.Length; i++)
        {
            int count = quantities.TryGetValue(diceSides[i], out var value) ? value : 0;
            var text = At(quantityTexts, i); if (text != null) text.text = count.ToString(CultureInfo.InvariantCulture);
            var plus = At(plusButtons, i); if (plus != null) plus.interactable = available;
            var minus = At(minusButtons, i); if (minus != null) minus.interactable = available && count > 0;
        }
    }
    private void Report(string text, bool warning = true)
    {
        // MapManager's error=true branch logs an error and can trigger Error Pause.
        FindFirstObjectByType<MapManager>()?.ImageFeedback(text, false);
        if (warning) Debug.LogWarning("[DnD Fusion] " + text, this);
        else Debug.Log("[DnD Fusion] " + text, this);
    }
    private void OnDestroy()
    { foreach (var listener in listeners) if (listener.Key != null) listener.Key.onClick.RemoveListener(listener.Value); }
}
