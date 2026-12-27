using System;
using EzySlice;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

/// <summary>
/// 斬れる物に付ける。EzySliceで2つに分け、できた破片にも同じ設定を引き継ぐので何度でも斬れる。
/// EzySliceの切り口は凹みのない形にしか対応していないので、箱などの凸形状で使う。
/// </summary>
// FragmentCreated は受け取る側が OnDisable で外すので、自動の後始末は不要
[NoAutoStaticsCleanup]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class SliceTarget : MonoBehaviour
{
    [Header("切り口に貼るマテリアル")]
    [SerializeField] private Material _crossSectionMaterial;
    [Header("これより小さい破片ができる切り方はしない（m³）")]
    [SerializeField] private float _minVolume = 0.002f;
    [Header("1m³あたりの重さ（kg）")]
    [SerializeField] private float _density = 100f;
    [Header("斬った瞬間に離れる速さ（m/s）")]
    [SerializeField] private float _separationSpeed = 0.6f;
    [Header("根元を地面に固定する（一番下の面が地面につながっている扱い）")]
    [SerializeField] private bool _isAnchored = true;
    [Header("接地面が元のこの割合より小さくなったら、固定をやめて倒す")]
    [SerializeField, Range(0f, 1f)] private float _minAnchorRatio = 0.1f;

    /// <summary>固定されていない破片ができたときに、破片とその体積（m³）を知らせる。</summary>
    public static event Action<SliceTarget, float> FragmentCreated;

    private const float GroundTolerance = 0.01f;

    // 最初に斬る前の、底の高さと接地面積。破片にも引き継ぐ
    private float _groundHeight;
    private float _originalBaseArea = -1f;

    /// <summary>地面に固定されているか。</summary>
    public bool IsAnchored => _isAnchored;

    // 切断で作ったメッシュは自動では消えないので、持ち主が消えるときに一緒に消す
    private Mesh _ownedMesh;

    private void OnDestroy()
    {
        if (_ownedMesh) Destroy(_ownedMesh);
    }

    /// <summary>
    /// 平面で斬る。成功すると元のオブジェクトは消え、upper（法線側）と lower に置き換わる。
    /// </summary>
    public bool TrySlice(Vector3 point, Vector3 normal, out SliceTarget upper, out SliceTarget lower)
    {
        upper = lower = null;

        SlicedHull hull = gameObject.Slice(point, normal, _crossSectionMaterial);
        if (hull == null) return false;

        float upperVolume = CalcVolume(hull.upperHull);
        float lowerVolume = CalcVolume(hull.lowerHull);
        if (upperVolume < _minVolume || lowerVolume < _minVolume)
        {
            if (hull.upperHull) Destroy(hull.upperHull);
            if (hull.lowerHull) Destroy(hull.lowerHull);
            return false;
        }

        DecideAnchors(hull, out bool isUpperAnchored, out bool isLowerAnchored);

        TryGetComponent(out Rigidbody body);
        TryGetComponent(out Collider sourceCollider);
        PhysicsMaterial physicsMaterial = sourceCollider ? sourceCollider.sharedMaterial : null;

        // 元の物が残っていると、同じフレームで破片とぶつかってしまうので先に止める
        gameObject.SetActive(false);
        upper = SetupPiece(hull.CreateUpperHull(gameObject, _crossSectionMaterial), hull.upperHull, upperVolume, isUpperAnchored, body, physicsMaterial, normal);
        lower = SetupPiece(hull.CreateLowerHull(gameObject, _crossSectionMaterial), hull.lowerHull, lowerVolume, isLowerAnchored, body, physicsMaterial, -normal);
        Destroy(gameObject);

        if (!isUpperAnchored) FragmentCreated?.Invoke(upper, upperVolume);
        if (!isLowerAnchored) FragmentCreated?.Invoke(lower, lowerVolume);
        return true;
    }

    /// <summary>斬ったあと、どちら側を地面に固定したままにするかを決める。</summary>
    private void DecideAnchors(SlicedHull hull, out bool isUpperAnchored, out bool isLowerAnchored)
    {
        isUpperAnchored = isLowerAnchored = false;
        if (!_isAnchored) return;

        if (_originalBaseArea < 0f)
        {
            _groundHeight = GetComponent<Renderer>().bounds.min.y;
            _originalBaseArea = CalcBaseArea(GetComponent<MeshFilter>().sharedMesh);
        }

        float upperArea = CalcBaseArea(hull.upperHull);
        float lowerArea = CalcBaseArea(hull.lowerHull);
        float minArea = _originalBaseArea * _minAnchorRatio;
        // 縦に斬ると両方とも地面につながったままになる。どちらも小さいときは、広い方だけ残す
        isUpperAnchored = upperArea >= minArea || upperArea >= lowerArea;
        isLowerAnchored = lowerArea >= minArea || lowerArea > upperArea;
    }

    /// <summary>地面の高さにある面の広さ（m²）。</summary>
    private float CalcBaseArea(Mesh mesh)
    {
        Vector3[] vertices = mesh.vertices;
        int[] triangles = mesh.triangles;
        Matrix4x4 toWorld = transform.localToWorldMatrix;
        for (int i = 0; i < vertices.Length; i++) vertices[i] = toWorld.MultiplyPoint3x4(vertices[i]);

        float limit = _groundHeight + GroundTolerance;
        float area = 0f;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 a = vertices[triangles[i]];
            Vector3 b = vertices[triangles[i + 1]];
            Vector3 c = vertices[triangles[i + 2]];
            if (a.y > limit || b.y > limit || c.y > limit) continue;
            area += Vector3.Cross(b - a, c - a).magnitude * 0.5f;
        }
        return area;
    }

    private SliceTarget SetupPiece(GameObject piece, Mesh mesh, float volume, bool isAnchored, Rigidbody source, PhysicsMaterial physicsMaterial, Vector3 pushDirection)
    {
        piece.name = "Piece";
        piece.layer = gameObject.layer;
        piece.transform.SetParent(transform.parent, false);

        var meshCollider = piece.AddComponent<MeshCollider>();
        meshCollider.convex = true;
        meshCollider.sharedMesh = mesh;
        meshCollider.sharedMaterial = physicsMaterial;

        // 固定された根元にはRigidbodyを付けないので、押されても動かない
        if (!isAnchored)
        {
            var body = piece.AddComponent<Rigidbody>();
            body.mass = Mathf.Max(0.1f, volume * _density);
            if (source && !source.isKinematic)
            {
                body.linearVelocity = source.GetPointVelocity(body.worldCenterOfMass);
                body.angularVelocity = source.angularVelocity;
            }
            body.linearVelocity += pushDirection.normalized * (_separationSpeed * 0.5f);
        }

        var target = piece.AddComponent<SliceTarget>();
        target._crossSectionMaterial = _crossSectionMaterial;
        target._minVolume = _minVolume;
        target._density = _density;
        target._separationSpeed = _separationSpeed;
        target._isAnchored = isAnchored;
        target._minAnchorRatio = _minAnchorRatio;
        target._groundHeight = _groundHeight;
        target._originalBaseArea = _originalBaseArea;
        target._ownedMesh = mesh;
        return target;
    }

    /// <summary>今の形の体積（m³）。閉じたメッシュであることが前提。</summary>
    public float CalcVolume()
    {
        return CalcVolume(GetComponent<MeshFilter>().sharedMesh);
    }

    private float CalcVolume(Mesh mesh)
    {
        if (!mesh) return 0f;
        Vector3[] vertices = mesh.vertices;
        int[] triangles = mesh.triangles;
        // 原点から離れていても誤差が出にくいように、メッシュの中心を基準にする
        Vector3 center = mesh.bounds.center;
        float sum = 0f;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 a = vertices[triangles[i]] - center;
            Vector3 b = vertices[triangles[i + 1]] - center;
            Vector3 c = vertices[triangles[i + 2]] - center;
            sum += Vector3.Dot(a, Vector3.Cross(b, c));
        }
        Vector3 scale = transform.lossyScale;
        return Mathf.Abs(sum / 6f * scale.x * scale.y * scale.z);
    }
}
