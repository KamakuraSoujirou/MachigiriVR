using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 斬って離れた破片を片付ける。シーンに1つ置く。
/// 小さい破片は一定時間で消し、数が上限を超えたら古いものから消す。地面に固定された根元は対象外。
/// </summary>
public class SliceFragmentCleaner : MonoBehaviour
{
    private struct Fragment
    {
        public SliceTarget Target;
        public float ExpireTime;
    }

    [Header("この体積より小さい破片は時間で消す（m³）")]
    [SerializeField, Min(0f)] private float _smallVolume = 0.3f;
    [Header("小さい破片が消えるまでの時間（秒）")]
    [SerializeField, Min(0f)] private float _smallLifetime = 5f;
    [Header("破片の数の上限")]
    [SerializeField, Min(0)] private int _maxFragments = 100;

    // できた順に並ぶので、先頭ほど古い
    private readonly List<Fragment> _fragments = new List<Fragment>();

    public int FragmentCount => _fragments.Count;

    private void OnEnable()
    {
        SliceTarget.FragmentCreated += Register;
    }

    private void OnDisable()
    {
        SliceTarget.FragmentCreated -= Register;
        _fragments.Clear();
    }

    private void Register(SliceTarget target, float volume)
    {
        float expireTime = volume < _smallVolume ? Time.time + _smallLifetime : float.PositiveInfinity;
        _fragments.Add(new Fragment { Target = target, ExpireTime = expireTime });
    }

    // 斬る処理の途中で消さないように、フレームの最後にまとめて片付ける
    private void LateUpdate()
    {
        int kept = 0;
        for (int i = 0; i < _fragments.Count; i++)
        {
            Fragment fragment = _fragments[i];
            // さらに斬られた破片は、もう消えている
            if (!fragment.Target) continue;
            if (Time.time >= fragment.ExpireTime)
            {
                Destroy(fragment.Target.gameObject);
                continue;
            }
            _fragments[kept++] = fragment;
        }
        _fragments.RemoveRange(kept, _fragments.Count - kept);

        int excess = _fragments.Count - _maxFragments;
        if (excess <= 0) return;
        for (int i = 0; i < excess; i++) Destroy(_fragments[i].Target.gameObject);
        _fragments.RemoveRange(0, excess);
    }
}
