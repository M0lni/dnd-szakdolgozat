using UnityEngine;

namespace DnD.Multiplayer
{
    [CreateAssetMenu(menuName = "DnD/Fusion Settings")]
    public sealed class DnDFusionSettings : ScriptableObject
    {
        public const string ResourceName = "DnDFusionSettings";
        [Tooltip("All peers must use the same region and app version.")]
        public string region = "eu";
        public string appVersion = "dnd-lobby-1";
        [Range(2, 32)] public int maxPlayers = 8; // Includes the DM.
        [HideInInspector] public string lobbyScenePath;
        [HideInInspector] public string joinScenePath;
        [HideInInspector] public string roomScenePath;
        [HideInInspector] public string battleScenePath;
    }
}
