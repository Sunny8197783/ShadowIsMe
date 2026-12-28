using System;
using EncoreOfShadows.Combat;
using EncoreOfShadows.Core;
using UnityEngine;

namespace EncoreOfShadows.Juice
{
    /// <summary>
    /// 앙상블의 연결선과 바닥 마법진입니다. 참여 인원이 늘수록 마법진의 꼭짓점이 늘어납니다.
    /// 히트스톱 중에도 움직이도록 실제 시간으로 재생합니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnsembleFinisherVfx : MonoBehaviour, IPoolable
    {
        private const int MAX_TETHERS = 9;
        private const int RING_SEGMENTS = 72;
        private const int MIN_POLYGON_SIDES = 3;
        private const float GROUND_OFFSET = 0.04f;
        private const float RUNE_RADIUS = 0.84f;

        [Header("재질")]
        [Tooltip("가산 혼합 파티클 재질. 정점 색을 써야 합니다")]
        [SerializeField] private Material _lineMaterial;
        [Tooltip("눈금 고리에 쓰는 끊어진 선 재질. 없으면 눈금을 그리지 않습니다")]
        [SerializeField] private Material _runeMaterial;

        [Header("시간")]
        [SerializeField, Range(0.1f, 2f)] private float _lifetime = 0.6f;
        [Tooltip("마법진이 다 펼쳐지는 데 걸리는 비율")]
        [SerializeField, Range(0.05f, 1f)] private float _expandPortion = 0.25f;

        [Header("모양")]
        [SerializeField, Range(0.01f, 0.5f)] private float _tetherWidth = 0.1f;
        [SerializeField, Range(0.01f, 0.5f)] private float _circleWidth = 0.07f;
        [SerializeField, Range(0.05f, 2f)] private float _runeWidth = 0.55f;
        [SerializeField, Range(0f, 720f)] private float _spinDegreesPerSecond = 120f;

        [Header("바닥을 밝히는 섬광")]
        [SerializeField, Range(0f, 200f)] private float _flashIntensity = 26f;
        [SerializeField, Range(0.5f, 5f)] private float _flashHeight = 1.6f;

        [Header("색")]
        [SerializeField] private Color _bodyColor = new Color(1f, 0.4f, 0.08f, 1f);
        [SerializeField] private Color _echoColor = new Color(0.22f, 0.4f, 1f, 1f);
        [SerializeField] private Color _finaleColor = new Color(1f, 0.72f, 0.2f, 1f);

        private readonly LineRenderer[] _tethers = new LineRenderer[MAX_TETHERS];
        private readonly ICombatActor[] _actors = new ICombatActor[MAX_TETHERS];
        private readonly Vector3[] _anchors = new Vector3[MAX_TETHERS];
        private Transform _circleRoot;
        private Transform _innerRoot;
        private LineRenderer _outerRing;
        private LineRenderer _innerRing;
        private LineRenderer _runeRing;
        private LineRenderer _polygonA;
        private LineRenderer _polygonB;
        private Light _flash;
        private Action<EnsembleFinisherVfx> _release;
        private Vector3 _impactPoint;
        private Color _outerColor;
        private Color _innerColor;
        private float _radius;
        private float _elapsed;
        private int _actorCount;
        private bool _isPinned;

        private void Awake()
        {
            _circleRoot = CreateFlatRoot("Circle", transform);
            _innerRoot = CreateFlatRoot("Inner", transform);
            _outerRing = CreateLine("OuterRing", _circleRoot, true, _circleWidth);
            _innerRing = CreateLine("InnerRing", _innerRoot, true, _circleWidth * 0.7f);
            _polygonA = CreateLine("PolygonA", _circleRoot, true, _circleWidth);
            _polygonB = CreateLine("PolygonB", _innerRoot, true, _circleWidth);
            if (_runeMaterial != null)
            {
                _runeRing = CreateLine("RuneRing", _innerRoot, true, _runeWidth);
                _runeRing.sharedMaterial = _runeMaterial;
                SetPolygon(_runeRing, RING_SEGMENTS, RUNE_RADIUS, 0f);
            }

            _flash = new GameObject("Flash").AddComponent<Light>();
            _flash.transform.SetParent(transform, false);
            _flash.transform.localPosition = Vector3.up * _flashHeight;
            _flash.type = LightType.Point;
            _flash.shadows = LightShadows.None;
            SetPolygon(_outerRing, RING_SEGMENTS, 1f, 0f);
            SetPolygon(_innerRing, RING_SEGMENTS, 0.62f, 0f);
            for (int i = 0; i < MAX_TETHERS; i++)
            {
                _tethers[i] = CreateLine("Tether", transform, false, _tetherWidth);
                _tethers[i].useWorldSpace = true;
                _tethers[i].positionCount = 2;
            }
        }

        public void OnSpawn()
        {
            _elapsed = 0f;
            _actorCount = 0;
            _isPinned = false;
        }

        public void OnDespawn()
        {
            Array.Clear(_actors, 0, _actors.Length);
            _actorCount = 0;
        }

        public void Play(in EnsembleResult result, Action<EnsembleFinisherVfx> release)
        {
            _release = release;
            _impactPoint = result.ImpactPoint;
            _radius = result.Radius;
            _outerColor = result.IsFinale ? _finaleColor : _echoColor;
            _innerColor = result.IsFinale ? _finaleColor : _bodyColor;
            _flash.color = _innerColor;
            _flash.range = _radius * 2f;
            transform.SetPositionAndRotation(result.GroundPoint + Vector3.up * GROUND_OFFSET, Quaternion.identity);

            _actorCount = Mathf.Min(result.Participants.Count, MAX_TETHERS);
            for (int i = 0; i < MAX_TETHERS; i++)
            {
                bool used = i < _actorCount;
                _tethers[i].enabled = used;
                if (used)
                {
                    _actors[i] = result.Participants[i];
                    _anchors[i] = _actors[i].TetherPoint;
                }
            }

            int sides = Mathf.Max(MIN_POLYGON_SIDES, _actorCount + 1);
            SetPolygon(_polygonA, sides, 1f, 0f);

            // 꼭짓점이 홀수면 하나씩 건너 이어 별을 그립니다.
            SetPolygon(_polygonB, sides, 0.98f, 180f / sides, sides >= 5 && sides % 2 == 1 ? 2 : 1);
            Refresh();
        }

        private void LateUpdate()
        {
            _elapsed += Time.unscaledDeltaTime;
            if (_elapsed >= _lifetime)
            {
                _release?.Invoke(this);
                return;
            }

            Refresh();
        }

        private void Refresh()
        {
            float t = Mathf.Clamp01(_elapsed / _lifetime);
            float expand = Mathf.Clamp01(t / _expandPortion);
            expand = 1f - (1f - expand) * (1f - expand) * (1f - expand);
            float fade = 1f - t * t;

            float spin = _elapsed * _spinDegreesPerSecond;
            float scale = Mathf.Max(0.01f, _radius * expand);
            _circleRoot.localScale = Vector3.one * scale;
            _innerRoot.localScale = Vector3.one * scale;
            _circleRoot.localRotation = Quaternion.Euler(-90f, spin, 0f);
            _innerRoot.localRotation = Quaternion.Euler(-90f, -spin, 0f);

            // 선 두께는 부모 크기에 비례해 커지므로 나눠서 항상 같은 굵기로 보이게 합니다.
            Color outer = Faded(_outerColor, fade);
            Color inner = Faded(_innerColor, fade);
            StyleCircleLine(_outerRing, outer, _circleWidth / scale);
            StyleCircleLine(_innerRing, inner, _circleWidth * 0.7f / scale);
            StyleCircleLine(_polygonA, outer, _circleWidth / scale);
            StyleCircleLine(_polygonB, inner, _circleWidth * 0.6f / scale);
            if (_runeRing != null)
            {
                StyleCircleLine(_runeRing, outer, _runeWidth / scale);
            }

            float glare = 1f - t;
            _flash.intensity = _flashIntensity * glare * glare * glare;

            // 게임 시간이 완전히 멈추면 역행입니다. 순간이동하는 인물을 선이 쫓아가지 않게 그 자리에 고정합니다.
            _isPinned |= Time.timeScale <= 0f;
            for (int i = 0; i < _actorCount; i++)
            {
                // 연출 도중 풀로 돌아간 분신은 마지막 위치에 고정합니다.
                Transform actorTransform = _actors[i].Transform;
                if (!_isPinned && actorTransform != null && actorTransform.gameObject.activeInHierarchy)
                {
                    _anchors[i] = _actors[i].TetherPoint;
                }

                _tethers[i].SetPosition(0, _anchors[i]);
                _tethers[i].SetPosition(1, _impactPoint);
                SetColor(_tethers[i], Faded(_actors[i].IsEcho ? _echoColor : _bodyColor, fade), Faded(Color.Lerp(_innerColor, Color.white, 0.45f), fade));
            }
        }

        private static Transform CreateFlatRoot(string name, Transform parent)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            return root;
        }

        private LineRenderer CreateLine(string name, Transform parent, bool loop, float width)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            var line = holder.AddComponent<LineRenderer>();
            line.sharedMaterial = _lineMaterial;
            line.useWorldSpace = false;
            line.loop = loop;
            line.alignment = loop ? LineAlignment.TransformZ : LineAlignment.View;
            line.widthMultiplier = width;
            line.numCornerVertices = loop ? 0 : 2;
            line.numCapVertices = loop ? 0 : 4;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private static void SetPolygon(LineRenderer line, int sides, float radius, float offsetDegrees, int step = 1)
        {
            line.positionCount = sides;
            for (int i = 0; i < sides; i++)
            {
                float angle = (i * step * 360f / sides + offsetDegrees) * Mathf.Deg2Rad;
                line.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f));
            }
        }

        private static void StyleCircleLine(LineRenderer line, Color color, float width)
        {
            SetColor(line, color, color);
            line.widthMultiplier = width;
        }

        private static void SetColor(LineRenderer line, Color start, Color end)
        {
            line.startColor = start;
            line.endColor = end;
        }

        private static Color Faded(Color color, float alpha)
        {
            color.a *= alpha;
            return color;
        }
    }
}
