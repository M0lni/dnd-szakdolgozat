using UnityEngine;
using UnityEngine.SceneManagement;

namespace DnD.Multiplayer
{
    public static class BattleTokenBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitialScene()
        {
            for (int i = 0; i < SceneManager.sceneCount; ++i) Activate(SceneManager.GetSceneAt(i));
        }
        private static void SceneLoaded(Scene scene, LoadSceneMode mode) => Activate(scene);
        private static void Activate(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var manager in root.GetComponentsInChildren<TokenManager>(true))
                {
                    // Managers belong outside hidden sidebar/modal pages. Only the manager
                    // itself is activated; unrelated UI parents are never opened here.
                    manager.enabled = true;
                    manager.gameObject.SetActive(true);
                    if (!manager.gameObject.activeInHierarchy)
                        Debug.LogError("[DnD Fusion] TokenManager is under an inactive parent. Move it outside hidden UI pages.", manager);
                }
        }
    }
}
