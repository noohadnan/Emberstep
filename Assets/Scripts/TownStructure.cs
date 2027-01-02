using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    /// <summary>Connect the town plan's separate movement boxes to the scenery they protect.</summary>
    internal sealed class TownStructure : MonoBehaviour
    {
        static readonly int Fracture = Shader.PropertyToID("_Fracture");
        static readonly int Inward = Shader.PropertyToID("_Inward");
        internal TownImpact Loose { get; private set; }
        internal int Damage { get; private set; }
        Transform _building;
        Renderer[] _faces;
        MaterialPropertyBlock[] _original;
        MaterialPropertyBlock _paint;

        static Vector2Int Key(Vector3 p) => new(Mathf.RoundToInt(p.x*100), Mathf.RoundToInt(p.z*100));

        internal static void Prepare(Transform environment)
        {
            var walls = environment.Find("Colliders");
            var buildings = environment.Find("Buildings");
            var props = environment.Find("Props");
            if (!walls || !buildings || !props) return;
            var owners = new Dictionary<Vector2Int,Transform>();
            foreach (Transform t in buildings) owners[Key(t.position)] = t;
            foreach (Transform t in props)
                if (t.TryGetComponent<TownImpact>(out _)) owners.TryAdd(Key(t.position),t);

            foreach (BoxCollider box in walls.GetComponentsInChildren<BoxCollider>())
            {
                if (!owners.TryGetValue(Key(box.transform.position), out var root))
                {
                    // Gate piers are separate solids either side of the opening.
                    foreach (Transform gate in buildings)
                    {
                        if (!gate.name.Contains("Gate") && !gate.name.Contains("Arch")) continue;
                        Vector3 local = gate.InverseTransformPoint(box.transform.position);
                        if (Mathf.Abs(local.z) < .65f && Mathf.Abs(local.x) < 5f) { root = gate; break; }
                    }
                }
                if (root == null) continue;
                var link = box.gameObject.AddComponent<TownStructure>();
                if (root.TryGetComponent<TownImpact>(out var item))
                {
                    link.Loose = item;
                    item.LinkSolid(box);
                }
                else link._building = root;
            }
        }

        internal void Strike(Vector3 point, Vector3 inward, int damage)
        {
            if (_building == null) return;
            if (_faces == null)
            {
                _paint = new MaterialPropertyBlock();
                _faces = _building.GetComponentsInChildren<Renderer>();
                _original = new MaterialPropertyBlock[_faces.Length];
                for (int i=0;i<_faces.Length;i++)
                {
                    _original[i] = new MaterialPropertyBlock();
                    _faces[i].GetPropertyBlock(_original[i]);
                }
            }
            Damage = Mathf.Min(100,Damage + damage);
            for (int i=0;i<_faces.Length;i++)
            {
                _faces[i].GetPropertyBlock(_paint);
                _paint.SetVector(Fracture,new Vector4(point.x,point.y,point.z,Damage*.01f));
                _paint.SetVector(Inward,inward);
                _faces[i].SetPropertyBlock(_paint);
            }
        }

        internal void Restore()
        {
            if (Damage == 0) return;
            Damage = 0;
            for (int i=0;i<_faces.Length;i++)
                _faces[i].SetPropertyBlock(_original[i].isEmpty ? null : _original[i]);
        }
    }
}
