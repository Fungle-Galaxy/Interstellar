using System;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace Interstellar.Game.UI;

internal sealed class SettingsUiDriver : MonoBehaviour
{
    private static bool _registered;

    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        ClassInjector.RegisterTypeInIl2Cpp<SettingsUiDriver>();
    }

    public SettingsUiDriver(IntPtr ptr) : base(ptr) { }

    private void Update()
    {
        SettingsUi.Tick();
    }
}
