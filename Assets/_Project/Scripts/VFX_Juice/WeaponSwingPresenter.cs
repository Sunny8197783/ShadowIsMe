using System;
using EncoreOfShadows.Data;
using EncoreOfShadows.TimeLoop;
using UnityEngine;

namespace EncoreOfShadows.Juice
{
    /// <summary>
    /// 베기 판정이 켜진 동안 칼날이 지나간 자리에 검기를 그립니다. 칼날의 길은 애니메이션에서 미리 떠 둔 것이라
    /// 칼과 어긋나지 않고, 스냅샷만 보므로 분신의 검기도 본체와 똑같이 나옵니다.
    /// </summary>
    [DefaultExecutionOrder(200)]
    [DisallowMultipleComponent]
    public sealed class WeaponSwingPresenter : MonoBehaviour
    {
        /// <summary>판정이 켜져 있는 동안 칼자루와 칼끝이 지나는 자리입니다. 시간 간격은 일정합니다.</summary>
        [Serializable]
        public struct BladePath
        {
            public Vector3[] Grips;
            public Vector3[] Tips;
        }

        private const int SEGMENTS = 28;

        [Header("참조")]
        [SerializeField] private ComboData _combo;
        [Tooltip("모델과 같은 기준점에 놓인 빈 메시")]
        [SerializeField] private MeshFilter _trail;
        [SerializeField] private Animator _animator;
        [Tooltip("콤보 순서대로. 연습장 씬을 다시 만들면 자동으로 채워집니다")]
        [SerializeField] private BladePath[] _paths = Array.Empty<BladePath>();

        [Header("검기")]
        [SerializeField] private Color _headColor = new Color(1f, 0.27f, 0.04f, 1f);
        [SerializeField] private Color _tailColor = new Color(0.9f, 0.03f, 0.01f, 0f);
        [Tooltip("칼날보다 얼마나 더 바깥까지 그릴지")]
        [SerializeField, Range(1f, 2f)] private float _reach = 1.2f;
        [Tooltip("머리에서 꼬리까지의 두께 (1 = 칼날 전체)")]
        [SerializeField] private AnimationCurve _thickness = new AnimationCurve(
            new Keyframe(0f, 0.55f), new Keyframe(0.25f, 0.85f), new Keyframe(1f, 0.04f));
        [SerializeField, Range(0.02f, 0.5f)] private float _fadeSeconds = 0.16f;

        private readonly Vector3[] _vertices = new Vector3[SEGMENTS * 2];
        private readonly Color[] _colors = new Color[SEGMENTS * 2];
        private ISnapshotSource _source;
        private MeshRenderer _renderer;
        private Mesh _mesh;
        private int _step;
        private float _progress;
        private float _strength;
        private Vector3 _lastPosition;
        private Quaternion _lastRotation;

        private void Awake()
        {
            _source = GetComponent<ISnapshotSource>();
            if (_source == null || _combo == null || _trail == null || _paths.Length < _combo.StepCount)
            {
                enabled = false;
                return;
            }

            _renderer = _trail.GetComponent<MeshRenderer>();
            _mesh = CreateMesh();
            _trail.sharedMesh = _mesh;
        }

        private void OnEnable() => Hide();

        private void OnDisable() => Hide();

        private void OnDestroy()
        {
            if (_mesh != null)
            {
                Destroy(_mesh);
            }
        }

        private void LateUpdate()
        {
            ref readonly FrameSnapshot snapshot = ref _source.Current;
            // 역행으로 시간이 멈추면 분신의 판정 표시가 켜진 채 남으므로, 시간이 흐를 때만 새로 그립니다.
            if (Time.timeScale > 0f
                && snapshot.Has(SnapshotFlags.HitboxActive)
                && snapshot.AnimStateHash == _combo.GetStateHash(snapshot.ComboStep))
            {
                _step = snapshot.ComboStep;
                _strength = 1f;
                _progress = GetProgress(snapshot.AnimStateTime);
                Transform trail = _trail.transform;
                trail.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                _lastPosition = trail.position;
                _lastRotation = trail.rotation;
            }
            else if (_strength > 0f)
            {
                // 판정이 꺼진 뒤에도 칼이 계속 나아가면 따라가고, 대시로 베기가 끊겼으면 그 자리에서 사라집니다.
                _progress = Mathf.Max(_progress, GetProgress(0f));

                // 이미 벤 자국은 몸이 대시하거나 역행해도 벤 자리에 남습니다. 역행 중에는 실제 시간으로 지웁니다.
                _trail.transform.SetPositionAndRotation(_lastPosition, _lastRotation);
                float deltaTime = Time.timeScale > 0f ? Time.deltaTime : Time.unscaledDeltaTime;
                _strength = Mathf.Max(0f, _strength - deltaTime / _fadeSeconds);
            }

            Draw();
        }

        /// <summary>
        /// 판정은 물리 틱에, 칼은 화면 프레임에 맞춰 움직입니다. 검기는 눈에 보이는 칼을 따라야 하므로
        /// 지금 화면에 나온 동작의 시각을 읽고, 읽을 수 없을 때만 녹화된 시각을 씁니다.
        /// </summary>
        private float GetProgress(float recordedSeconds)
        {
            float seconds = recordedSeconds;
            if (_animator != null)
            {
                int hash = _combo.GetStateHash(_step);
                AnimatorStateInfo state = _animator.IsInTransition(0)
                    ? _animator.GetNextAnimatorStateInfo(0)
                    : _animator.GetCurrentAnimatorStateInfo(0);
                if (state.shortNameHash == hash)
                {
                    seconds = state.normalizedTime * state.length;
                }
            }

            ComboStep step = _combo[_step];
            return Mathf.Clamp01((seconds - step.Startup) / step.Active);
        }

        private void Draw()
        {
            _renderer.enabled = _strength > 0f;
            if (!_renderer.enabled)
            {
                return;
            }

            // 사라지는 동안 꼬리가 머리를 따라잡아 베고 지나간 느낌을 남깁니다.
            BladePath path = _paths[_step];
            float tail = Mathf.Lerp(_progress, 0f, 0.3f + 0.7f * _strength);
            for (int i = 0; i < SEGMENTS; i++)
            {
                float along = i / (SEGMENTS - 1f);
                float time = Mathf.Lerp(_progress, tail, along);
                Vector3 grip = Sample(path.Grips, time);
                Vector3 tip = Vector3.LerpUnclamped(grip, Sample(path.Tips, time), _reach);
                _vertices[i * 2] = tip;
                _vertices[i * 2 + 1] = Vector3.Lerp(tip, grip, _thickness.Evaluate(along));

                Color color = Color.Lerp(_headColor, _tailColor, along);
                color.a *= _strength;
                _colors[i * 2] = color;
                _colors[i * 2 + 1] = color;
            }

            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_colors);
        }

        private static Vector3 Sample(Vector3[] points, float time)
        {
            float position = time * (points.Length - 1);
            int index = Mathf.Clamp((int)position, 0, points.Length - 2);
            return Vector3.Lerp(points[index], points[index + 1], position - index);
        }

        private void Hide()
        {
            _strength = 0f;
            _progress = 0f;
            if (_renderer != null)
            {
                _renderer.enabled = false;
            }
        }

        private Mesh CreateMesh()
        {
            var uvs = new Vector2[SEGMENTS * 2];
            var triangles = new int[(SEGMENTS - 1) * 6];
            for (int i = 0; i < SEGMENTS; i++)
            {
                float along = i / (SEGMENTS - 1f);
                uvs[i * 2] = new Vector2(along, 1f);
                uvs[i * 2 + 1] = new Vector2(along, 0f);
                if (i == SEGMENTS - 1)
                {
                    break;
                }

                int vertex = i * 2;
                int triangle = i * 6;
                triangles[triangle] = vertex;
                triangles[triangle + 1] = vertex + 1;
                triangles[triangle + 2] = vertex + 2;
                triangles[triangle + 3] = vertex + 2;
                triangles[triangle + 4] = vertex + 1;
                triangles[triangle + 5] = vertex + 3;
            }

            var mesh = new Mesh { name = "SlashTrail" };
            mesh.MarkDynamic();
            mesh.SetVertices(_vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.bounds = new Bounds(Vector3.up, Vector3.one * 8f);
            return mesh;
        }
    }
}
