using Il2CppInterop.Runtime.Injection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Interstellar;

internal class SceneHook : MonoBehaviour
{
    static SceneHook()
    {
        ClassInjector.RegisterTypeInIl2Cpp<SceneHook>();
    }

    internal static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded +=
            (UnityEngine.Events.UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode _)
    {
        new GameObject("VC_Manager").AddComponent<SceneHook>();

        switch (scene.name)
        {
            case "MainMenu":
            case "MatchMaking":
                VoiceRoom.CloseCurrentRoom();
                break;
        }
    }

    void Update()
    {
        VoiceConfig.FlushPending();
        switch (SceneManager.GetActiveScene().name)
        {
            case "OnlineGame":
            case "EndGame":
                HudState.UpdateHud();
                RoomUpdateDriver.Update();
                break;
        }
    }
}
