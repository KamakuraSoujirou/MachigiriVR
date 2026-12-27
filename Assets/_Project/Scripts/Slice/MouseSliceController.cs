using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// VR機材がないPCで切断を試すための操作。
/// 左ドラッグで引いた線のとおりに、線に触れている SliceTarget をすべて斬る。
/// </summary>
public class MouseSliceController : MonoBehaviour
{
    private const int LineSamples = 48;

    [SerializeField] private Camera _camera;
    [Header("ドラッグ中の線（なくても動く）")]
    [SerializeField] private LineRenderer _dragLine;
    [Header("破片の数を画面に出すため（なくても動く）")]
    [SerializeField] private SliceFragmentCleaner _cleaner;
    [Header("斬撃が届く距離（m）")]
    [SerializeField] private float _maxDistance = 50f;
    [Header("これより短いドラッグは無視する（ピクセル）")]
    [SerializeField] private float _minDragPixels = 20f;

    private readonly HashSet<SliceTarget> _hitTargets = new HashSet<SliceTarget>();
    private readonly List<GameObject> _templates = new List<GameObject>();
    private Vector2 _dragStart;
    private bool _isDragging;
    private int _lastCutCount;
    private double _lastCutMilliseconds;
    private GUIStyle _labelStyle;

    private void Awake()
    {
        // Rで元に戻せるように、シーンに置いてある物の控えを取っておく
        foreach (SliceTarget target in FindObjectsByType<SliceTarget>())
        {
            GameObject source = target.gameObject;
            source.SetActive(false);
            GameObject template = Instantiate(source, source.transform.parent);
            template.name = source.name;
            template.hideFlags = HideFlags.HideInHierarchy;
            source.SetActive(true);
            _templates.Add(template);
        }
        if (_dragLine) _dragLine.enabled = false;
    }

    private void Update()
    {
        Mouse mouse = Mouse.current;
        if (mouse != null) UpdateDrag(mouse);

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (keyboard.spaceKey.wasPressedThisFrame) SliceRandom();
        if (keyboard.rKey.wasPressedThisFrame) ResetTargets();
    }

    private void UpdateDrag(Mouse mouse)
    {
        Vector2 position = mouse.position.ReadValue();
        if (mouse.leftButton.wasPressedThisFrame)
        {
            _dragStart = position;
            _isDragging = true;
        }
        if (!_isDragging) return;

        if (_dragLine)
        {
            _dragLine.enabled = true;
            _dragLine.SetPosition(0, _camera.ScreenToWorldPoint(new Vector3(_dragStart.x, _dragStart.y, 1f)));
            _dragLine.SetPosition(1, _camera.ScreenToWorldPoint(new Vector3(position.x, position.y, 1f)));
        }

        if (!mouse.leftButton.wasReleasedThisFrame) return;
        _isDragging = false;
        if (_dragLine) _dragLine.enabled = false;
        if (Vector2.Distance(_dragStart, position) >= _minDragPixels) SliceByScreenLine(_dragStart, position);
    }

    /// <summary>画面上の線で斬る。斬れた数を返す。</summary>
    public int SliceByScreenLine(Vector2 from, Vector2 to)
    {
        Vector3 fromDirection = _camera.ScreenPointToRay(from).direction;
        Vector3 toDirection = _camera.ScreenPointToRay(to).direction;
        Vector3 normal = Vector3.Cross(fromDirection, toDirection).normalized;
        if (normal == Vector3.zero) return 0;

        _hitTargets.Clear();
        for (int i = 0; i <= LineSamples; i++)
        {
            Ray ray = _camera.ScreenPointToRay(Vector2.Lerp(from, to, (float)i / LineSamples));
            foreach (RaycastHit hit in Physics.RaycastAll(ray, _maxDistance))
            {
                if (hit.collider.TryGetComponent(out SliceTarget target)) _hitTargets.Add(target);
            }
        }

        var stopwatch = Stopwatch.StartNew();
        int count = 0;
        foreach (SliceTarget target in _hitTargets)
        {
            if (target.TrySlice(_camera.transform.position, normal, out _, out _)) count++;
        }
        _lastCutMilliseconds = stopwatch.Elapsed.TotalMilliseconds;
        _lastCutCount = count;
        return count;
    }

    /// <summary>どれか1つを狙って、ランダムな角度で斬る。</summary>
    public int SliceRandom()
    {
        SliceTarget[] targets = FindObjectsByType<SliceTarget>();
        if (targets.Length == 0) return 0;

        SliceTarget target = targets[Random.Range(0, targets.Length)];
        Vector2 center = _camera.WorldToScreenPoint(target.GetComponent<Renderer>().bounds.center);
        float angle = Random.Range(0f, Mathf.PI);
        Vector2 half = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (Screen.height * 0.25f);
        return SliceByScreenLine(center - half, center + half);
    }

    /// <summary>斬る前の状態に戻す。</summary>
    public void ResetTargets()
    {
        foreach (SliceTarget target in FindObjectsByType<SliceTarget>()) Destroy(target.gameObject);
        foreach (GameObject template in _templates)
        {
            GameObject copy = Instantiate(template, template.transform.parent);
            copy.name = template.name;
            copy.hideFlags = HideFlags.None;
            copy.SetActive(true);
        }
        _lastCutCount = 0;
        _lastCutMilliseconds = 0;
    }

    private void OnGUI()
    {
        // Gameビューの大きさが変わっても読めるように、画面の高さに合わせる
        int fontSize = Mathf.Max(12, Screen.height / 30);
        _labelStyle ??= new GUIStyle(GUI.skin.label);
        _labelStyle.fontSize = fontSize;
        string text = $"左ドラッグ：斬る\nSpace：ランダムに斬る\nR：元に戻す\n直近の切断：{_lastCutCount}個　{_lastCutMilliseconds:F1} ms";
        if (_cleaner) text += $"\n破片：{_cleaner.FragmentCount}個";
        GUI.Label(new Rect(fontSize, fontSize * 0.5f, Screen.width, fontSize * 8f), text, _labelStyle);
    }
}
