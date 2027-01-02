using UnityEngine;
using UnityEngine.Rendering;

namespace Emberstep
{
    /// <summary>A short strip of swept steel. The translucent belly narrows towards a bright cutting edge.</summary>
    internal sealed class SlashRibbon
    {
        const int Capacity = 96, Width = 5;
        struct Sample { public Vector3 Hilt, Tip; public float Time; }
        readonly Sample[] _path = new Sample[Capacity];
        readonly Vector3[] _vertices = new Vector3[Capacity * Width];
        readonly Color[] _colors = new Color[Capacity * Width];
        readonly int[] _indices = new int[(Capacity - 1) * (Width - 1) * 6];
        readonly MeshRenderer _renderer;
        readonly Mesh _mesh;
        readonly Material _material;
        int _start, _count, _serial = -1;
        float _life, _breadth;
        Color _tint;

        public SlashRibbon(Transform root)
        {
            var go = new GameObject("Blade arc");
            go.transform.SetParent(root, false);
            _mesh = new Mesh { name = "Swept edge" };
            _mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = go.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
            _material = new Material(Shader.Find("Sprites/Default")) { mainTexture = Texture2D.whiteTexture };
            _renderer.sharedMaterial = _material;
            int k = 0;
            for (int i = 0; i < Capacity - 1; i++)
                for (int j = 0; j < Width - 1; j++)
                {
                    int a = i * Width + j, b = a + Width;
                    _indices[k++] = a; _indices[k++] = b; _indices[k++] = a + 1;
                    _indices[k++] = a + 1; _indices[k++] = b; _indices[k++] = b + 1;
                }
        }

        public void Add(Vector3 hilt, Vector3 tip, float time, Move move, int serial)
        {
            if (_serial != serial)
            {
                _serial = serial;
                _start = _count = 0;
                _life = move.Sunfall ? .145f : move.Heavy ? .115f : .085f;
                _breadth = move.Sunfall ? 1f : move.Heavy ? .76f : .56f;
                _tint = move.Sunfall ? Palette.LanternCore : move.Unblockable ? Palette.SlashHeavyEdge : move.Heavy ? Palette.SlashHeavyCore : Palette.LanternCore;
            }
            if (_count > 0 && (_path[(_start + _count - 1) % Capacity].Tip - tip).sqrMagnitude < 0.0004f) return;
            if (_count == Capacity) { _start = (_start + 1) % Capacity; _count--; }
            _path[(_start + _count++) % Capacity] = new Sample { Hilt = hilt, Tip = tip, Time = time };
        }

        public void Draw()
        {
            if (_count == 0) return;
            while (_count > 0 && Time.time - _path[_start].Time > _life)
            {
                _start = (_start + 1) % Capacity;
                _count--;
            }
            _renderer.enabled = _count > 1;
            if (_count < 2) return;
            var local = _renderer.transform.worldToLocalMatrix;
            for (int i = 0; i < _count; i++)
            {
                var sample = _path[(_start + i) % Capacity];
                // Round only the interior of the wake. The front always touches the actual blade.
                if (i > 0 && i < _count - 1)
                {
                    var prev = _path[(_start + i - 1) % Capacity];
                    var next = _path[(_start + i + 1) % Capacity];
                    sample.Tip += (prev.Tip + next.Tip - 2f * sample.Tip) * .23f;
                    sample.Hilt += (prev.Hilt + next.Hilt - 2f * sample.Hilt) * .23f;
                }
                float life = Mathf.Clamp01(1f - (Time.time - sample.Time) / _life);
                float w = Mathf.SmoothStep(0f, 1f, life) * Mathf.Min(1f, i * .32f);
                Vector3 tip = local.MultiplyPoint3x4(sample.Tip);
                Vector3 span = (tip - local.MultiplyPoint3x4(sample.Hilt)) * _breadth;
                int k = i * Width;
                _vertices[k] = tip - span * (0.82f * w);
                _vertices[k + 1] = tip - span * (0.22f * w);
                _vertices[k + 2] = tip - span * (0.048f * w);
                _vertices[k + 3] = tip;
                _vertices[k + 4] = tip + span * (0.036f * w);
                _colors[k] = _colors[k + 4] = Palette.WithAlpha(_tint, 0f);
                _colors[k + 1] = Palette.WithAlpha(_tint, 0.19f * w);
                _colors[k + 2] = Palette.WithAlpha(_tint, 0.58f * w);
                _colors[k + 3] = Palette.WithAlpha(Palette.SlashLight * 1.6f, 0.86f * w);
            }
            _mesh.Clear();
            _mesh.SetVertices(_vertices, 0, _count * Width);
            _mesh.SetColors(_colors, 0, _count * Width);
            _mesh.SetTriangles(_indices, 0, (_count - 1) * (Width - 1) * 6, 0);
        }

        public void Dispose()
        {
            Object.Destroy(_material);
            Object.Destroy(_mesh);
        }
    }
}
