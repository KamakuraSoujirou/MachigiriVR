using System.Collections;
using UnityEngine;
using UnityEngine.XR.Management;

/// <summary>
/// このオブジェクトがあるシーンでだけVRを起動する。
/// プロジェクト全体の自動起動は切ってあるので、VRで遊ぶシーンには必ず1つ置く。
/// </summary>
public class XRSessionStarter : MonoBehaviour
{
    private XRManagerSettings _manager;
    private bool _isStarted;

    private IEnumerator Start()
    {
        XRGeneralSettings settings = XRGeneralSettings.Instance;
        _manager = settings ? settings.Manager : null;
        if (!_manager)
        {
            Debug.LogError("XRSessionStarter: XR Plug-in Managementの設定が見つかりません", this);
            yield break;
        }

        yield return _manager.InitializeLoader();
        if (!_manager.activeLoader)
        {
            Debug.LogError("XRSessionStarter: VRを起動できませんでした。SteamVRとヘッドセットの接続を確認してください", this);
            yield break;
        }

        _manager.StartSubsystems();
        _isStarted = true;
    }

    private void OnDestroy()
    {
        if (!_isStarted) return;
        _manager.StopSubsystems();
        _manager.DeinitializeLoader();
    }
}
