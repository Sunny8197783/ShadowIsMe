using EncoreOfShadows.TimeLoop;
using UnityEngine;

namespace EncoreOfShadows.Juice
{
    /// <summary>
    /// 대시하는 동안 모델의 자세를 떠서 잔상을 남깁니다. 스냅샷만 보므로 분신이 재생하는 대시에도 잔상이 남습니다.
    /// 잔상 오브젝트는 시작할 때 모두 만들어 돌려 씁니다.
    /// </summary>
    [DefaultExecutionOrder(300)]
    [DisallowMultipleComponent]
    public sealed class DashAfterimageEmitter : MonoBehaviour
    {
        private sealed class Afterimage
        {
            public GameObject Root;
            public Transform[] Parts;
            public MeshFilter[] Filters;
            public MeshRenderer[] Renderers;
            public Mesh[] BakedMeshes;
            public float Age;
            public float HueShift;
            public float LifeScale;
        }

        private static readonly int LifeProperty = Shader.PropertyToID("_Life");
        private static readonly int HueShiftProperty = Shader.PropertyToID("_HueShift");

        [Header("대상")]
        [Tooltip("잔상으로 뜰 MeshRenderer 또는 SkinnedMeshRenderer")]
        [SerializeField] private Renderer[] _sources = System.Array.Empty<Renderer>();
        [SerializeField] private Material _ghostMaterial;

        [Header("잔상")]
        [SerializeField, Range(1, 16)] private int _capacity = 6;
        [SerializeField, Range(0.01f, 0.2f)] private float _interval = 0.035f;
        [SerializeField, Range(0.05f, 1f)] private float _lifetime = 0.28f;

        private ISnapshotSource _source;
        private MaterialPropertyBlock _properties;
        private Afterimage[] _images;
        private float _nextEmitAt;
        private int _next;

        private void Awake()
        {
            _source = GetComponent<ISnapshotSource>();
            _properties = new MaterialPropertyBlock();
            if (_source == null || _ghostMaterial == null || _sources.Length == 0)
            {
                enabled = false;
                return;
            }

            _images = new Afterimage[_capacity];
            for (int i = 0; i < _capacity; i++)
            {
                _images[i] = CreateImage();
            }
        }

        private void OnDisable()
        {
            if (_images == null)
            {
                return;
            }

            foreach (Afterimage image in _images)
            {
                if (image.Root != null)
                {
                    image.Root.SetActive(false);
                }
            }
        }

        private void OnDestroy()
        {
            if (_images == null)
            {
                return;
            }

            foreach (Afterimage image in _images)
            {
                foreach (Mesh mesh in image.BakedMeshes)
                {
                    if (mesh != null)
                    {
                        Destroy(mesh);
                    }
                }

                if (image.Root != null)
                {
                    Destroy(image.Root);
                }
            }
        }

        private void LateUpdate()
        {
            FadeImages();
            if (_source.Current.Has(SnapshotFlags.Dashing) && Time.time >= _nextEmitAt)
            {
                _nextEmitAt = Time.time + _interval;
                Emit();
            }
        }

        private void FadeImages()
        {
            for (int i = 0; i < _images.Length; i++)
            {
                Afterimage image = _images[i];
                if (!image.Root.activeSelf)
                {
                    continue;
                }

                image.Age += Time.deltaTime;
                if (image.Age >= _lifetime)
                {
                    image.Root.SetActive(false);
                    continue;
                }

                SetLife(image, 1f - image.Age / _lifetime);
            }
        }

        private void Emit()
        {
            Afterimage image = _images[_next];
            _next = (_next + 1) % _images.Length;
            for (int i = 0; i < _sources.Length; i++)
            {
                Renderer source = _sources[i];
                Transform sourceTransform = source.transform;
                image.Parts[i].SetPositionAndRotation(sourceTransform.position, sourceTransform.rotation);
                image.Parts[i].localScale = sourceTransform.lossyScale;
                if (source is SkinnedMeshRenderer skinned)
                {
                    skinned.BakeMesh(image.BakedMeshes[i], true);
                }
            }

            // 분신이 남긴 잔상은 그 분신의 색조와 남은 수명을 따릅니다. 본체에는 이 값이 없습니다.
            _sources[0].GetPropertyBlock(_properties);
            image.HueShift = _properties.HasFloat(HueShiftProperty) ? _properties.GetFloat(HueShiftProperty) : 0f;
            image.LifeScale = _properties.HasFloat(LifeProperty) ? _properties.GetFloat(LifeProperty) : 1f;
            image.Age = 0f;
            SetLife(image, 1f);
            image.Root.SetActive(true);
        }

        private void SetLife(Afterimage image, float life)
        {
            _properties.Clear();
            _properties.SetFloat(LifeProperty, life * image.LifeScale);
            _properties.SetFloat(HueShiftProperty, image.HueShift);
            for (int i = 0; i < image.Renderers.Length; i++)
            {
                image.Renderers[i].SetPropertyBlock(_properties);
            }
        }

        private Afterimage CreateImage()
        {
            int count = _sources.Length;
            var image = new Afterimage
            {
                Root = new GameObject($"{name}_Afterimage"),
                Parts = new Transform[count],
                Filters = new MeshFilter[count],
                Renderers = new MeshRenderer[count],
                BakedMeshes = new Mesh[count],
            };

            for (int i = 0; i < count; i++)
            {
                var part = new GameObject("Part");
                part.transform.SetParent(image.Root.transform, false);
                image.Parts[i] = part.transform;
                image.Filters[i] = part.AddComponent<MeshFilter>();
                image.Renderers[i] = part.AddComponent<MeshRenderer>();
                image.Renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                AssignMesh(image, i);
            }

            image.Root.SetActive(false);
            return image;
        }

        private void AssignMesh(Afterimage image, int index)
        {
            Mesh mesh;
            if (_sources[index] is SkinnedMeshRenderer)
            {
                mesh = image.BakedMeshes[index] = new Mesh { name = "BakedAfterimage" };
            }
            else
            {
                mesh = _sources[index].GetComponent<MeshFilter>().sharedMesh;
            }

            image.Filters[index].sharedMesh = mesh;
            var materials = new Material[Mathf.Max(1, _sources[index].sharedMaterials.Length)];
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = _ghostMaterial;
            }

            image.Renderers[index].sharedMaterials = materials;
        }
    }
}
